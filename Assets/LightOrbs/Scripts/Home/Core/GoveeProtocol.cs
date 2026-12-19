// Govee LAN (UDP) API message building/parsing.
// Source: https://app-h5.govee.com/user-manual/wlan-guide (verified 2026-12-13)
using System;
using System.Collections.Generic;

namespace LightOrbs.Home.Core
{
    public sealed class GoveeDevice
    {
        public string Ip;
        public string Device;   // MAC-like unique id, e.g. "02:00:00:00:00:01:72:4E"
        public string Sku;      // model, e.g. "H6199"
        public string BleVersionHard, BleVersionSoft, WifiVersionHard, WifiVersionSoft;
        public override string ToString() => Sku + " " + Device + " @ " + Ip;
    }

    public sealed class GoveeStatus
    {
        public bool On;
        public int Brightness;      // 1-100
        public byte R, G, B;
        public int ColorTemKelvin;  // 2000-9000, 0 when in RGB mode on some firmwares
    }

    public static class GoveeProtocol
    {
        public const string MulticastAddress = "239.255.255.250";
        public const int ScanPort = 4001;     // devices listen here (multicast)
        public const int ResponsePort = 4002; // client listens here for scan replies
        public const int ControlPort = 4003;  // devices listen here for commands (unicast)
        public const int MinKelvin = 2000, MaxKelvin = 9000;

        static string Msg(string cmd, Dictionary<string, object> data)
            => MiniJson.Serialize(new Dictionary<string, object>
            {
                ["msg"] = new Dictionary<string, object> { ["cmd"] = cmd, ["data"] = data ?? new Dictionary<string, object>() }
            });

        public static string BuildScan()
            => Msg("scan", new Dictionary<string, object> { ["account_topic"] = "reserve" });

        public static string BuildTurn(bool on)
            => Msg("turn", new Dictionary<string, object> { ["value"] = on ? 1 : 0 });

        /// <summary>Brightness percent, clamped to the documented 1..100 range.</summary>
        public static string BuildBrightness(int percent)
            => Msg("brightness", new Dictionary<string, object> { ["value"] = Clamp(percent, 1, 100) });

        /// <summary>
        /// RGB color. kelvin = 0 means "use RGB". A non-zero kelvin is clamped to 2000..9000 and the
        /// device uses color temperature instead of RGB.
        /// </summary>
        public static string BuildColor(byte r, byte g, byte b, int kelvin = 0)
        {
            int k = kelvin <= 0 ? 0 : Clamp(kelvin, MinKelvin, MaxKelvin);
            return Msg("colorwc", new Dictionary<string, object>
            {
                ["color"] = new Dictionary<string, object> { ["r"] = (int)r, ["g"] = (int)g, ["b"] = (int)b },
                ["colorTemInKelvin"] = k
            });
        }

        /// <summary>Float color 0..1 convenience (e.g. from a Unity Color).</summary>
        public static string BuildColor01(float r, float g, float b)
            => BuildColor(To255(r), To255(g), To255(b));

        public static string BuildDevStatus() => Msg("devStatus", null);

        public static byte To255(float v) => (byte)Clamp((int)Math.Round(v * 255f), 0, 255);

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>Returns the "cmd" of a Govee packet or null if it isn't one.</summary>
        public static string GetCommand(string json, out Dictionary<string, object> data)
        {
            data = null;
            if (!MiniJson.TryParse(json, out var root)) return null;
            var msg = MiniJson.Obj(root, "msg");
            if (msg == null) return null;
            data = MiniJson.Obj(msg, "data");
            return MiniJson.Str(msg, "cmd");
        }

        public static bool TryParseScanResponse(string json, out GoveeDevice device)
        {
            device = null;
            if (GetCommand(json, out var d) != "scan" || d == null) return false;
            var ip = MiniJson.Str(d, "ip");
            if (string.IsNullOrEmpty(ip)) return false; // our own scan request echoes back without ip
            device = new GoveeDevice
            {
                Ip = ip,
                Device = MiniJson.Str(d, "device"),
                Sku = MiniJson.Str(d, "sku"),
                BleVersionHard = MiniJson.Str(d, "bleVersionHard"),
                BleVersionSoft = MiniJson.Str(d, "bleVersionSoft"),
                WifiVersionHard = MiniJson.Str(d, "wifiVersionHard"),
                WifiVersionSoft = MiniJson.Str(d, "wifiVersionSoft"),
            };
            return true;
        }

        public static bool TryParseStatus(string json, out GoveeStatus status)
        {
            status = null;
            if (GetCommand(json, out var d) != "devStatus" || d == null || !d.ContainsKey("onOff")) return false;
            var c = d.TryGetValue("color", out var co) ? co as Dictionary<string, object> : null;
            status = new GoveeStatus
            {
                On = MiniJson.Int(d, "onOff") == 1,
                Brightness = MiniJson.Int(d, "brightness") ?? 0,
                R = (byte)Clamp(MiniJson.Int(c, "r") ?? 0, 0, 255),
                G = (byte)Clamp(MiniJson.Int(c, "g") ?? 0, 0, 255),
                B = (byte)Clamp(MiniJson.Int(c, "b") ?? 0, 0, 255),
                ColorTemKelvin = MiniJson.Int(d, "colorTemInKelvin") ?? 0,
            };
            return true;
        }
    }
}
