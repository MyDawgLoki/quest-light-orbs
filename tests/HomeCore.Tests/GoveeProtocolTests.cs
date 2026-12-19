using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using LightOrbs.Home.Core;
using Xunit;

public class GoveeProtocolTests
{
    [Fact] public void Scan_matches_spec()
        => Assert.Equal("{\"msg\":{\"cmd\":\"scan\",\"data\":{\"account_topic\":\"reserve\"}}}", GoveeProtocol.BuildScan());

    [Theory, InlineData(true, 1), InlineData(false, 0)]
    public void Turn(bool on, int v)
        => Assert.Equal("{\"msg\":{\"cmd\":\"turn\",\"data\":{\"value\":" + v + "}}}", GoveeProtocol.BuildTurn(on));

    [Theory, InlineData(0, 1), InlineData(1, 1), InlineData(55, 55), InlineData(100, 100), InlineData(250, 100)]
    public void Brightness_clamped(int input, int expected)
        => Assert.Equal("{\"msg\":{\"cmd\":\"brightness\",\"data\":{\"value\":" + expected + "}}}", GoveeProtocol.BuildBrightness(input));

    [Fact] public void Color_rgb_mode_uses_kelvin_zero()
        => Assert.Equal("{\"msg\":{\"cmd\":\"colorwc\",\"data\":{\"color\":{\"r\":255,\"g\":0,\"b\":128},\"colorTemInKelvin\":0}}}",
            GoveeProtocol.BuildColor(255, 0, 128));

    [Theory, InlineData(1000, 2000), InlineData(7200, 7200), InlineData(12000, 9000)]
    public void Color_kelvin_clamped(int k, int expected)
    {
        GoveeProtocol.GetCommand(GoveeProtocol.BuildColor(0, 0, 0, k), out var d);
        Assert.Equal(expected, MiniJson.Int(d, "colorTemInKelvin"));
    }

    [Fact] public void Color01_converts()
    {
        GoveeProtocol.GetCommand(GoveeProtocol.BuildColor01(1f, 0.5f, -1f), out var d);
        var c = (Dictionary<string, object>)d["color"];
        Assert.Equal(255, MiniJson.Int(c, "r")); Assert.Equal(128, MiniJson.Int(c, "g")); Assert.Equal(0, MiniJson.Int(c, "b"));
    }

    [Fact] public void DevStatus_has_empty_data()
        => Assert.Equal("{\"msg\":{\"cmd\":\"devStatus\",\"data\":{}}}", GoveeProtocol.BuildDevStatus());

    const string ScanReply = @"{""msg"":{""cmd"":""scan"",""data"":{""ip"":""192.0.2.23"",""device"":""02:00:00:00:00:01:72:4E"",""sku"":""H6199"",""bleVersionHard"":""3.01.01"",""bleVersionSoft"":""1.03.01"",""wifiVersionHard"":""1.00.10"",""wifiVersionSoft"":""1.02.03""}}}";

    [Fact] public void Parses_scan_reply()
    {
        Assert.True(GoveeProtocol.TryParseScanResponse(ScanReply, out var dev));
        Assert.Equal("192.0.2.23", dev.Ip); Assert.Equal("H6199", dev.Sku);
        Assert.Equal("02:00:00:00:00:01:72:4E", dev.Device); Assert.Equal("1.02.03", dev.WifiVersionSoft);
    }

    [Fact] public void Own_scan_echo_is_not_a_device()
        => Assert.False(GoveeProtocol.TryParseScanResponse(GoveeProtocol.BuildScan(), out _));

    [Theory, InlineData("not json"), InlineData("{}"), InlineData("{\"msg\":{\"cmd\":\"turn\",\"data\":{}}}")]
    public void Rejects_garbage(string s) => Assert.False(GoveeProtocol.TryParseScanResponse(s, out _));

    [Fact] public void Parses_status()
    {
        var json = "{\"msg\":{\"cmd\":\"devStatus\",\"data\":{\"onOff\":1,\"brightness\":100,\"color\":{\"r\":255,\"g\":0,\"b\":0},\"colorTemInKelvin\":7200}}}";
        Assert.True(GoveeProtocol.TryParseStatus(json, out var s));
        Assert.True(s.On); Assert.Equal(100, s.Brightness); Assert.Equal(255, s.R); Assert.Equal(0, s.G); Assert.Equal(7200, s.ColorTemKelvin);
    }

    [Fact] public async Task Udp_loopback_fake_device_answers_devStatus()
    {
        using var device = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)device.Client.LocalEndPoint).Port;
        var serverTask = Task.Run(async () =>
        {
            var req = await device.ReceiveAsync();
            var cmd = GoveeProtocol.GetCommand(Encoding.UTF8.GetString(req.Buffer), out _);
            Assert.Equal("devStatus", cmd);
            var reply = Encoding.UTF8.GetBytes("{\"msg\":{\"cmd\":\"devStatus\",\"data\":{\"onOff\":0,\"brightness\":5,\"color\":{\"r\":1,\"g\":2,\"b\":3},\"colorTemInKelvin\":0}}}");
            await device.SendAsync(reply, reply.Length, req.RemoteEndPoint);
        });
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var bytes = Encoding.UTF8.GetBytes(GoveeProtocol.BuildDevStatus());
        await client.SendAsync(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
        var recv = client.ReceiveAsync();
        Assert.Same(recv, await Task.WhenAny(recv, Task.Delay(3000)));
        var got = await recv;
        Assert.True(GoveeProtocol.TryParseStatus(Encoding.UTF8.GetString(got.Buffer), out var st));
        Assert.False(st.On); Assert.Equal(5, st.Brightness); Assert.Equal(3, st.B);
        await serverTask;
    }
}
