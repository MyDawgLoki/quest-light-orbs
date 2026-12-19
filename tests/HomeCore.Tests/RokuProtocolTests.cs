using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using LightOrbs.Home.Core;
using Xunit;

public class RokuProtocolTests
{
    [Theory]
    [InlineData("PowerOn"), InlineData("PowerOff"), InlineData("Power"), InlineData("VolumeUp"), InlineData("VolumeDown"),
     InlineData("VolumeMute"), InlineData("Play"), InlineData("Home"), InlineData("Back"), InlineData("Up"), InlineData("Down"),
     InlineData("Left"), InlineData("Right"), InlineData("Select"), InlineData("InputHDMI1"), InlineData("InputHDMI4")]
    public void Keypress_url(string key)
        => Assert.Equal("http://192.0.2.126:8060/keypress/" + key, RokuProtocol.KeypressUrl("192.0.2.126", key));

    [Theory, InlineData("volumeup"), InlineData("Nuke"), InlineData(""), InlineData(null)]
    public void Unknown_keys_throw(string key) => Assert.Throws<ArgumentException>(() => RokuProtocol.KeypressUrl("192.0.2.126", key));

    [Fact] public void Device_info_url() => Assert.Equal("http://192.0.2.126:8060/query/device-info", RokuProtocol.DeviceInfoUrl("192.0.2.126"));

    public const string SampleXml = @"<?xml version=""1.0"" encoding=""UTF-8"" ?>
<device-info>
  <udn>28001240-0000-1000-8000-d4e22f000000</udn>
  <serial-number>X01900000000</serial-number>
  <vendor-name>Hisense</vendor-name>
  <model-name>65R6E3</model-name>
  <is-tv>true</is-tv>
  <user-device-name>Living Room TV</user-device-name>
  <friendly-device-name>Living Room TV</friendly-device-name>
  <software-version>12.5.0</software-version>
  <power-mode>DisplayOff</power-mode>
  <supports-suspend>true</supports-suspend>
</device-info>";

    [Fact] public void Parses_device_info()
    {
        var d = RokuProtocol.ParseDeviceInfo(SampleXml);
        Assert.Equal("Hisense", d.VendorName); Assert.Equal("65R6E3", d.ModelName); Assert.True(d.IsTv);
        Assert.Equal("Living Room TV", d.FriendlyName); Assert.Equal("DisplayOff", d.PowerMode); Assert.False(d.IsOn);
        Assert.True(d.SupportsSuspend);
    }

    [Fact] public void Non_device_info_returns_null() => Assert.Null(RokuProtocol.ParseDeviceInfo("<html>nope</html>"));

    [Fact] public async Task Fake_ecp_server_receives_empty_post()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string requestLine = null; string body = "x";
        var server = Task.Run(async () =>
        {
            using var c = await listener.AcceptTcpClientAsync();
            var s = c.GetStream();
            var buf = new byte[4096]; var sb = new StringBuilder();
            while (!sb.ToString().Contains("\r\n\r\n")) { int n = await s.ReadAsync(buf, 0, buf.Length); if (n == 0) break; sb.Append(Encoding.ASCII.GetString(buf, 0, n)); }
            var raw = sb.ToString();
            requestLine = raw.Substring(0, raw.IndexOf("\r\n"));
            body = raw.Substring(raw.IndexOf("\r\n\r\n") + 4);
            var resp = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await s.WriteAsync(resp, 0, resp.Length);
        });
        using var http = new HttpClient();
        var url = RokuProtocol.KeypressUrl("127.0.0.1", "VolumeMute").Replace(":8060", ":" + port);
        var r = await http.PostAsync(url, new ByteArrayContent(Array.Empty<byte>()));
        await server; listener.Stop();
        Assert.True(r.IsSuccessStatusCode);
        Assert.Equal("POST /keypress/VolumeMute HTTP/1.1", requestLine);
        Assert.Equal("", body);
    }
}
