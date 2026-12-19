// Roku External Control Protocol (ECP) helpers.
// Source: https://developer.roku.com/docs/developer-program/dev-tools/external-control-api.md
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LightOrbs.Home.Core
{
    public sealed class RokuDeviceInfo
    {
        public string VendorName, ModelName, FriendlyName, UserDeviceName, SerialNumber, PowerMode, SoftwareVersion;
        public bool IsTv;
        public bool? SupportsSuspend;
        public bool IsOn => string.Equals(PowerMode, "PowerOn", StringComparison.OrdinalIgnoreCase);
    }

    public static class RokuProtocol
    {
        public const int Port = 8060;

        /// <summary>Keys the app uses. All are documented ECP keypress names.</summary>
        public static readonly HashSet<string> KnownKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "Home", "Rev", "Fwd", "Play", "Select", "Left", "Right", "Down", "Up", "Back",
            "InstantReplay", "Info", "Backspace", "Search", "Enter",
            "VolumeDown", "VolumeUp", "VolumeMute", "PowerOff", "PowerOn", "Power",
            "ChannelUp", "ChannelDown", "InputTuner", "InputHDMI1", "InputHDMI2", "InputHDMI3", "InputHDMI4", "InputAV1",
            "FindRemote"
        };

        public static bool IsKnownKey(string key) => key != null && KnownKeys.Contains(key);

        public static string BaseUrl(string host) => "http://" + host + ":" + Port;

        /// <summary>URL for an empty-body POST. Throws for unknown key names so typos fail loudly.</summary>
        public static string KeypressUrl(string host, string key)
        {
            if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("host required");
            if (!IsKnownKey(key)) throw new ArgumentException("Unknown Roku key: " + key);
            return BaseUrl(host) + "/keypress/" + key;
        }

        public static string DeviceInfoUrl(string host) => BaseUrl(host) + "/query/device-info";

        /// <summary>Very small XML field extractor (device-info is a flat element list).</summary>
        public static string XmlField(string xml, string tag)
        {
            if (xml == null) return null;
            var m = Regex.Match(xml, "<" + Regex.Escape(tag) + ">([^<]*)</" + Regex.Escape(tag) + ">");
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
        }

        public static RokuDeviceInfo ParseDeviceInfo(string xml)
        {
            if (xml == null || xml.IndexOf("<device-info", StringComparison.Ordinal) < 0) return null;
            string sus = XmlField(xml, "supports-suspend");
            return new RokuDeviceInfo
            {
                VendorName = XmlField(xml, "vendor-name"),
                ModelName = XmlField(xml, "model-name"),
                FriendlyName = XmlField(xml, "friendly-device-name"),
                UserDeviceName = XmlField(xml, "user-device-name"),
                SerialNumber = XmlField(xml, "serial-number"),
                PowerMode = XmlField(xml, "power-mode"),
                SoftwareVersion = XmlField(xml, "software-version"),
                IsTv = string.Equals(XmlField(xml, "is-tv"), "true", StringComparison.OrdinalIgnoreCase),
                SupportsSuspend = sus == null ? (bool?)null : string.Equals(sus, "true", StringComparison.OrdinalIgnoreCase),
            };
        }
    }
}
