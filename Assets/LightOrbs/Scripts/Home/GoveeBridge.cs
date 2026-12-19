using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LightOrbs.Home.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LightOrbs.Home
{
    /// <summary>
    /// Govee LAN API over UDP. Scan = multicast to 239.255.255.250:4001, replies on :4002.
    /// Commands = unicast JSON to device:4003. Protocol strings come from Core/GoveeProtocol (unit-tested).
    /// Each device must have "LAN Control" switched on in the Govee Home app.
    /// </summary>
    public class GoveeBridge : MonoBehaviour
    {
        public bool scanOnStart = true;
        [Tooltip("Minimum gap between packets to the same device (ms). Govee strips drop bursts.")]
        public int perDeviceIntervalMs = 60;

        public readonly Dictionary<string, GoveeDevice> DevicesByIp = new Dictionary<string, GoveeDevice>();
        public event Action<GoveeDevice> DeviceFound;
        public event Action<string, GoveeStatus> StatusReceived;

        UdpClient _rx, _tx;
        Thread _rxThread, _txThread;
        volatile bool _running;
        MulticastLock _mlock;
        readonly ConcurrentQueue<Action> _main = new ConcurrentQueue<Action>();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        CommandThrottle<(string ip, string json)> _queue;
        readonly AutoResetEvent _wake = new AutoResetEvent(false);

        void Start()
        {
            _queue = new CommandThrottle<(string, string)>(perDeviceIntervalMs, () => _clock.ElapsedMilliseconds);
            _mlock = MulticastLock.Acquire("LightOrbs-Govee");
            try
            {
                _rx = new UdpClient(AddressFamily.InterNetwork);
                _rx.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _rx.Client.Bind(new IPEndPoint(IPAddress.Any, GoveeProtocol.ResponsePort));
                _rx.JoinMulticastGroup(IPAddress.Parse(GoveeProtocol.MulticastAddress));
                _tx = new UdpClient(AddressFamily.InterNetwork);
                _tx.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
            }
            catch (Exception e)
            {
                Debug.LogError("[LightOrbs] Govee sockets failed: " + e.Message);
                return;
            }
            _running = true;
            _rxThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "GoveeRx" };
            _txThread = new Thread(SendLoop) { IsBackground = true, Name = "GoveeTx" };
            _rxThread.Start(); _txThread.Start();
            if (scanOnStart) Scan();
        }

        void Update()
        {
            while (_main.TryDequeue(out var a)) a();
        }

        public void Scan()
        {
            if (_tx == null) return;
            var bytes = Encoding.UTF8.GetBytes(GoveeProtocol.BuildScan());
            try { _tx.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Parse(GoveeProtocol.MulticastAddress), GoveeProtocol.ScanPort)); }
            catch (Exception e) { Debug.LogWarning("[LightOrbs] Govee scan send failed: " + e.Message); }
        }

        public void SetPower(string ip, bool on) => Enqueue(ip, GoveeProtocol.BuildTurn(on), "turn");
        public void SetBrightness(string ip, int pct) => Enqueue(ip, GoveeProtocol.BuildBrightness(pct), "bright");
        public void SetColor(string ip, Color c) => Enqueue(ip, GoveeProtocol.BuildColor01(c.r, c.g, c.b), "color");
        public void RequestStatus(string ip) => Enqueue(ip, GoveeProtocol.BuildDevStatus(), "status");

        void Enqueue(string ip, string json, string kind)
        {
            if (string.IsNullOrEmpty(ip) || _queue == null) return;
            // coalesce: newest color/brightness per device wins
            _queue.Enqueue((ip, json), ip + "|" + kind);
            _wake.Set();
        }

        void SendLoop()
        {
            while (_running)
            {
                long wait = _queue.MsUntilReady();
                if (wait < 0) { _wake.WaitOne(250); continue; }
                if (wait > 0) { Thread.Sleep((int)Math.Min(wait, 250)); continue; }
                if (_queue.TryDequeue(out var cmd))
                {
                    try
                    {
                        var b = Encoding.UTF8.GetBytes(cmd.json);
                        _tx.Send(b, b.Length, new IPEndPoint(IPAddress.Parse(cmd.ip), GoveeProtocol.ControlPort));
                    }
                    catch (Exception e) { var m = e.Message; _main.Enqueue(() => Debug.LogWarning("[LightOrbs] Govee send failed: " + m)); }
                }
            }
        }

        void ReceiveLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _rx.Receive(ref any);
                    var json = Encoding.UTF8.GetString(data);
                    var from = any.Address.ToString();
                    if (GoveeProtocol.TryParseScanResponse(json, out var dev))
                        _main.Enqueue(() => { DevicesByIp[dev.Ip] = dev; Debug.Log("[LightOrbs] Govee found " + dev); DeviceFound?.Invoke(dev); });
                    else if (GoveeProtocol.TryParseStatus(json, out var st))
                        _main.Enqueue(() => StatusReceived?.Invoke(from, st));
                }
                catch (SocketException) { if (!_running) break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception e) { var m = e.Message; _main.Enqueue(() => Debug.LogWarning("[LightOrbs] Govee rx: " + m)); }
            }
        }

        void OnDestroy()
        {
            _running = false;
            _wake.Set();
            try { _rx?.Close(); } catch (Exception) { }
            try { _tx?.Close(); } catch (Exception) { }
            _mlock?.Dispose();
        }
    }
}
