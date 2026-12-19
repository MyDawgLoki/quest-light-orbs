// Deako local integration (TCP/telnet, port 23) message building/parsing.
// Sources (verified 2026-12-13):
//   https://github.com/DeakoLights/local-integrations/blob/master/API.md  (v1.5)
//   pydeako 0.6.0 (pydeako/models/_request.py, discover/_discover.py) used by Home Assistant.
// Notes:
//   * One JSON object per line, CRLF separated. Send no faster than every 800 ms.
//   * API.md says mDNS service "_telnet" / name "local-integration"; pydeako (newer) browses "_deako._tcp.local.".
using System;
using System.Collections.Generic;
using System.Text;

namespace LightOrbs.Home.Core
{
    public sealed class DeakoDevice
    {
        public string Uuid, Name, Capabilities;
        public bool Power;
        public int? Dim; // 0..100, null for non-dimmers
        public bool CanDim => Capabilities != null && Capabilities.Contains("dim");
        public override string ToString() => Name + " (" + Uuid + ") power=" + Power + (Dim.HasValue ? " dim=" + Dim : "");
    }

    public enum DeakoMessageKind { Unknown, DeviceListResponse, DeviceFound, StateChange, ControlResponse, PingResponse, Error }

    public sealed class DeakoMessage
    {
        public DeakoMessageKind Kind;
        public string Type, TransactionId, Status, ErrorCode, ErrorMessage;
        public int? NumberOfDevices;
        public DeakoDevice Device;          // DEVICE_FOUND
        public string Target;               // EVENT / DEVICE_STATE_CHANGE
        public bool? Power; public int? Dim; // EVENT state
        public string Raw;
    }

    public static class DeakoProtocol
    {
        public const int Port = 23;
        public const int MinCommandIntervalMs = 800;
        public const string Destination = "deako";
        public const string MdnsServiceType = "_deako._tcp.local.";       // pydeako
        public const string MdnsLegacyServiceType = "_telnet._tcp.local."; // API.md v1.2
        public const string Crlf = "\r\n";

        static Dictionary<string, object> Base(string type, string src, string txId) => new Dictionary<string, object>
        {
            ["transactionId"] = string.IsNullOrEmpty(txId) ? Guid.NewGuid().ToString() : txId,
            ["type"] = type,
            ["dst"] = Destination,
            ["src"] = string.IsNullOrEmpty(src) ? "light_orbs" : src,
        };

        public static string BuildDeviceList(string src, string txId = null) => MiniJson.Serialize(Base("DEVICE_LIST", src, txId));

        public static string BuildPing(string src, string txId = null) => MiniJson.Serialize(Base("PING", src, txId));

        /// <summary>CONTROL; dim omitted when null (matches pydeako). dim clamped 0..100.</summary>
        public static string BuildControl(string src, string targetUuid, bool power, int? dim = null, string txId = null)
        {
            if (string.IsNullOrEmpty(targetUuid)) throw new ArgumentException("targetUuid required");
            var state = new Dictionary<string, object> { ["power"] = power };
            if (dim.HasValue) state["dim"] = Math.Max(0, Math.Min(100, dim.Value));
            var m = Base("CONTROL", src, txId);
            m["data"] = new Dictionary<string, object> { ["target"] = targetUuid, ["state"] = state };
            return MiniJson.Serialize(m);
        }

        /// <summary>Appends the CRLF terminator required on the wire.</summary>
        public static string Frame(string json) => json + Crlf;

        public static DeakoMessage Parse(string line)
        {
            var msg = new DeakoMessage { Raw = line, Kind = DeakoMessageKind.Unknown };
            if (string.IsNullOrWhiteSpace(line) || !MiniJson.TryParse(line.Trim(), out var rootObj)) return msg;
            var root = rootObj as Dictionary<string, object>;
            if (root == null) return msg;
            msg.Type = MiniJson.Str(root, "type");
            msg.TransactionId = MiniJson.Str(root, "transactionId");
            msg.Status = MiniJson.Str(root, "status");
            var data = root.TryGetValue("data", out var dObj) ? dObj as Dictionary<string, object> : null;

            if (msg.Status == "error")
            {
                msg.Kind = DeakoMessageKind.Error;
                msg.ErrorCode = MiniJson.Str(data, "code");
                msg.ErrorMessage = MiniJson.Str(data, "message");
                return msg;
            }

            switch (msg.Type)
            {
                case "DEVICE_LIST":
                    msg.Kind = DeakoMessageKind.DeviceListResponse;
                    msg.NumberOfDevices = MiniJson.Int(data, "number_of_devices");
                    break;
                case "DEVICE_FOUND":
                    msg.Kind = DeakoMessageKind.DeviceFound;
                    var st = data != null && data.TryGetValue("state", out var so) ? so as Dictionary<string, object> : null;
                    msg.Device = new DeakoDevice
                    {
                        Uuid = MiniJson.Str(data, "uuid"),
                        Name = MiniJson.Str(data, "name"),
                        Capabilities = MiniJson.Str(data, "capabilities"),
                        Power = MiniJson.Bool(st, "power") ?? false,
                        Dim = MiniJson.Int(st, "dim"),
                    };
                    break;
                case "EVENT":
                    if (MiniJson.Str(data, "eventType") == "DEVICE_STATE_CHANGE")
                    {
                        msg.Kind = DeakoMessageKind.StateChange;
                        msg.Target = MiniJson.Str(data, "target");
                        var es = data != null && data.TryGetValue("state", out var eo) ? eo as Dictionary<string, object> : null;
                        msg.Power = MiniJson.Bool(es, "power");
                        msg.Dim = MiniJson.Int(es, "dim");
                    }
                    break;
                case "CONTROL": msg.Kind = DeakoMessageKind.ControlResponse; break;
                case "PING": msg.Kind = DeakoMessageKind.PingResponse; break;
            }
            return msg;
        }
    }

    /// <summary>Splits a TCP byte/char stream into CRLF (or LF) terminated lines.</summary>
    public sealed class LineSplitter
    {
        readonly StringBuilder _buf = new StringBuilder();
        readonly Decoder _decoder = Encoding.UTF8.GetDecoder();

        public IEnumerable<string> Push(byte[] bytes, int offset, int count)
        {
            var chars = new char[_decoder.GetCharCount(bytes, offset, count)];
            _decoder.GetChars(bytes, offset, count, chars, 0);
            return Push(new string(chars));
        }

        public IEnumerable<string> Push(string text)
        {
            var lines = new List<string>();
            _buf.Append(text);
            while (true)
            {
                string s = _buf.ToString();
                int nl = s.IndexOf('\n');
                if (nl < 0) break;
                string line = s.Substring(0, nl).TrimEnd('\r');
                _buf.Remove(0, nl + 1);
                if (line.Length > 0) lines.Add(line);
            }
            return lines;
        }

        public int PendingChars => _buf.Length;
    }
}
