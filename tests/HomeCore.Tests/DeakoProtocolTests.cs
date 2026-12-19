using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using LightOrbs.Home.Core;
using Xunit;

public class DeakoProtocolTests
{
    static Dictionary<string, object> J(string s) => (Dictionary<string, object>)MiniJson.Parse(s);

    [Fact] public void Device_list_request_fields()
    {
        var m = J(DeakoProtocol.BuildDeviceList("light_orbs", "015c44d3-abec-4be0-bb0d-34adb4b81559"));
        Assert.Equal("015c44d3-abec-4be0-bb0d-34adb4b81559", m["transactionId"]);
        Assert.Equal("DEVICE_LIST", m["type"]); Assert.Equal("deako", m["dst"]); Assert.Equal("light_orbs", m["src"]);
        Assert.False(m.ContainsKey("data"));
    }

    [Fact] public void Generates_uuid_v4_transaction_ids()
    {
        var a = J(DeakoProtocol.BuildDeviceList("x"))["transactionId"] as string;
        var b = J(DeakoProtocol.BuildDeviceList("x"))["transactionId"] as string;
        Assert.True(Guid.TryParse(a, out _)); Assert.NotEqual(a, b);
    }

    [Fact] public void Control_with_dim()
    {
        var json = DeakoProtocol.BuildControl("light_orbs", "uuid-1", true, 42, "t1");
        Assert.Equal("{\"transactionId\":\"t1\",\"type\":\"CONTROL\",\"dst\":\"deako\",\"src\":\"light_orbs\",\"data\":{\"target\":\"uuid-1\",\"state\":{\"power\":true,\"dim\":42}}}", json);
    }

    [Fact] public void Control_without_dim_omits_it()
    {
        var st = (Dictionary<string, object>)((Dictionary<string, object>)J(DeakoProtocol.BuildControl("s", "u", false))["data"])["state"];
        Assert.Equal(false, st["power"]); Assert.False(st.ContainsKey("dim"));
    }

    [Theory, InlineData(-5, 0), InlineData(150, 100)]
    public void Control_dim_clamped(int dim, int expected)
    {
        var st = (Dictionary<string, object>)((Dictionary<string, object>)J(DeakoProtocol.BuildControl("s", "u", true, dim))["data"])["state"];
        Assert.Equal(expected, MiniJson.Int(st, "dim"));
    }

    [Fact] public void Control_requires_target() => Assert.Throws<ArgumentException>(() => DeakoProtocol.BuildControl("s", "", true));

    [Fact] public void Frame_appends_crlf() => Assert.EndsWith("}\r\n", DeakoProtocol.Frame(DeakoProtocol.BuildPing("s")));

    [Fact] public void Parse_device_list_response()
    {
        var m = DeakoProtocol.Parse("{\"transactionId\":\"t\",\"type\":\"DEVICE_LIST\",\"dst\":\"ACME Corp\",\"src\":\"deako\",\"timestamp\":1,\"status\":\"ok\",\"data\":{\"number_of_devices\":30}}");
        Assert.Equal(DeakoMessageKind.DeviceListResponse, m.Kind); Assert.Equal(30, m.NumberOfDevices); Assert.Equal("t", m.TransactionId);
    }

    [Fact] public void Parse_device_found()
    {
        var m = DeakoProtocol.Parse("{\"type\":\"DEVICE_FOUND\",\"src\":\"deako\",\"timestamp\":1,\"data\":{\"name\":\"Living Room\",\"uuid\":\"3748292-28388292-8474728293-8838383\",\"capabilities\":\"power+dim\",\"state\":{\"power\":false,\"dim\":21}}}");
        Assert.Equal(DeakoMessageKind.DeviceFound, m.Kind);
        Assert.Equal("Living Room", m.Device.Name); Assert.Equal("3748292-28388292-8474728293-8838383", m.Device.Uuid);
        Assert.True(m.Device.CanDim); Assert.False(m.Device.Power); Assert.Equal(21, m.Device.Dim);
    }

    [Fact] public void Parse_power_only_device()
    {
        var m = DeakoProtocol.Parse("{\"type\":\"DEVICE_FOUND\",\"src\":\"deako\",\"data\":{\"name\":\"Porch\",\"uuid\":\"p\",\"capabilities\":\"power\",\"state\":{\"power\":true}}}");
        Assert.False(m.Device.CanDim); Assert.True(m.Device.Power); Assert.Null(m.Device.Dim);
    }

    [Fact] public void Parse_state_change_event()
    {
        var m = DeakoProtocol.Parse("{\"type\":\"EVENT\",\"src\":\"deako\",\"timestamp\":1,\"data\":{\"eventType\":\"DEVICE_STATE_CHANGE\",\"target\":\"abc\",\"state\":{\"power\":true,\"dim\":80}}}");
        Assert.Equal(DeakoMessageKind.StateChange, m.Kind); Assert.Equal("abc", m.Target); Assert.True(m.Power); Assert.Equal(80, m.Dim);
    }

    [Fact] public void Parse_error()
    {
        var m = DeakoProtocol.Parse("{\"transactionId\":\"t\",\"type\":\"CONTROL\",\"dst\":\"ACME Corp\",\"src\":\"deako\",\"timestamp\":1,\"status\":\"error\",\"data\":{\"code\":\"DEVICE_BUSY\",\"message\":\"Device is busy\"}}");
        Assert.Equal(DeakoMessageKind.Error, m.Kind); Assert.Equal("DEVICE_BUSY", m.ErrorCode);
    }

    [Theory, InlineData(""), InlineData("garbage"), InlineData("[1,2]")]
    public void Parse_garbage_is_unknown(string s) => Assert.Equal(DeakoMessageKind.Unknown, DeakoProtocol.Parse(s).Kind);

    [Fact] public void LineSplitter_handles_partial_and_multiple_lines()
    {
        var sp = new LineSplitter();
        Assert.Empty(sp.Push("{\"a\":"));
        var l1 = sp.Push("1}\r\n{\"b\":2}\r\n{\"c\"").ToList();
        Assert.Equal(new[] { "{\"a\":1}", "{\"b\":2}" }, l1);
        Assert.Equal(new[] { "{\"c\":3}" }, sp.Push(":3}\n").ToList());
        Assert.Equal(0, sp.PendingChars);
    }

    [Fact] public void LineSplitter_handles_split_utf8()
    {
        var sp = new LineSplitter();
        var bytes = Encoding.UTF8.GetBytes("{\"name\":\"Café\"}\r\n");
        int cut = Array.IndexOf(bytes, (byte)0xC3) + 1; // split inside é
        Assert.Empty(sp.Push(bytes, 0, cut));
        Assert.Equal("{\"name\":\"Café\"}", sp.Push(bytes, cut, bytes.Length - cut).Single());
    }

    [Fact] public async Task Fake_bridge_device_list_round_trip()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var c = await listener.AcceptTcpClientAsync();
            var s = c.GetStream();
            var sp = new LineSplitter(); var buf = new byte[1024]; string req = null;
            while (req == null) { int n = await s.ReadAsync(buf, 0, buf.Length); if (n == 0) return; req = sp.Push(buf, 0, n).FirstOrDefault(); }
            var tx = MiniJson.Str((Dictionary<string, object>)MiniJson.Parse(req), "transactionId");
            var reply = "{\"transactionId\":\"" + tx + "\",\"type\":\"DEVICE_LIST\",\"dst\":\"light_orbs\",\"src\":\"deako\",\"timestamp\":1,\"status\":\"ok\",\"data\":{\"number_of_devices\":2}}\r\n"
                      + "{\"type\":\"DEVICE_FOUND\",\"src\":\"deako\",\"timestamp\":1,\"data\":{\"name\":\"Kitchen\",\"uuid\":\"k1\",\"capabilities\":\"power+dim\",\"state\":{\"power\":true,\"dim\":50}}}\r\n"
                      + "{\"type\":\"DEVICE_FOUND\",\"src\":\"deako\",\"timestamp\":1,\"data\":{\"name\":\"Porch\",\"uuid\":\"p1\",\"capabilities\":\"power\",\"state\":{\"power\":false}}}\r\n";
            var b = Encoding.UTF8.GetBytes(reply);
            await s.WriteAsync(b, 0, b.Length);
        });
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var ns = client.GetStream();
        var outb = Encoding.UTF8.GetBytes(DeakoProtocol.Frame(DeakoProtocol.BuildDeviceList("light_orbs")));
        await ns.WriteAsync(outb, 0, outb.Length);
        var splitter = new LineSplitter(); var msgs = new List<DeakoMessage>(); var rb = new byte[4096];
        while (msgs.Count < 3) { int n = await ns.ReadAsync(rb, 0, rb.Length); if (n == 0) break; msgs.AddRange(splitter.Push(rb, 0, n).Select(DeakoProtocol.Parse)); }
        await server; listener.Stop();
        Assert.Equal(2, msgs[0].NumberOfDevices);
        Assert.Equal(new[] { "Kitchen", "Porch" }, msgs.Skip(1).Select(m => m.Device.Name));
    }
}
