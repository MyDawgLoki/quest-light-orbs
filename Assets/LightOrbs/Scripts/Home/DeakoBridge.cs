using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LightOrbs.Home.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LightOrbs.Home
{
    /// <summary>
    /// Deako local integration: TCP port 23 to the bridge switch, CRLF-delimited JSON,
    /// at most one command every 800 ms (CommandThrottle, coalesced per switch so the newest dim level wins).
    /// Reconnects automatically. Set bridgeHost to the reserved IP of the Deako bridge switch.
    /// </summary>
    public class DeakoBridge : MonoBehaviour
    {
        [Tooltip("Reserved IP of the Deako switch acting as the local-integration bridge.")]
        public string bridgeHost = "";
        public int port = DeakoProtocol.Port;
        public string clientName = "light_orbs";

        public readonly Dictionary<string, DeakoDevice> Devices = new Dictionary<string, DeakoDevice>();
        public event Action<DeakoDevice> DeviceUpdated;
        public bool Connected { get; private set; }

        readonly ConcurrentQueue<Action> _main = new ConcurrentQueue<Action>();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        CommandThrottle<string> _queue;
        Thread _thread;
        volatile bool _running;
        TcpClient _client;

        void Start()
        {
            _queue = new CommandThrottle<string>(DeakoProtocol.MinCommandIntervalMs, () => _clock.ElapsedMilliseconds);
            if (string.IsNullOrWhiteSpace(bridgeHost))
            {
                // VERIFY/TODO: on-device mDNS discovery (_deako._tcp) needs Android NsdManager via AndroidJavaProxy.
                // For now use tools/lan_smoke_test.py --deako-discover on the PC to find the IP, then reserve it on the router.
                Debug.LogWarning("[LightOrbs] DeakoBridge.bridgeHost is empty; Deako disabled.");
                return;
            }
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "Deako" };
            _thread.Start();
        }

        void Update()
        {
            while (_main.TryDequeue(out var a)) a();
        }

        /// <summary>Set power and (for dimmers) dim 0..100. dim null = leave level alone.</summary>
        public void SetState(string uuid, bool power, int? dim)
        {
            if (string.IsNullOrEmpty(uuid) || _queue == null) return;
            if (dim.HasValue && Devices.TryGetValue(uuid, out var d) && !d.CanDim) dim = null;
            // Build the JSON at send time? No: transactionId only needs to be unique, so build now.
            _queue.Enqueue(DeakoProtocol.BuildControl(clientName, uuid, power, dim), uuid);
        }

        public void Toggle(string uuid)
        {
            if (Devices.TryGetValue(uuid, out var d)) SetState(uuid, !d.Power, null);
        }

        public void RefreshDevices() => _queue?.Enqueue(DeakoProtocol.BuildDeviceList(clientName), "__list");

        void Run()
        {
            int backoffMs = 1000;
            while (_running)
            {
                try
                {
                    using (_client = new TcpClient())
                    {
                        var ar = _client.BeginConnect(bridgeHost, port, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(4000)) throw new TimeoutException("connect timeout");
                        _client.EndConnect(ar);
                        _client.NoDelay = true;
                        var stream = _client.GetStream();
                        stream.ReadTimeout = 200;
                        _main.Enqueue(() => { Connected = true; Debug.Log("[LightOrbs] Deako connected " + bridgeHost); });
                        backoffMs = 1000;
                        RefreshDevices();

                        var splitter = new LineSplitter();
                        var buf = new byte[4096];
                        while (_running && _client.Connected)
                        {
                            // send (throttled)
                            if (_queue.TryDequeue(out var json))
                            {
                                var b = Encoding.UTF8.GetBytes(DeakoProtocol.Frame(json));
                                stream.Write(b, 0, b.Length);
                            }
                            // receive
                            if (stream.DataAvailable)
                            {
                                int n = stream.Read(buf, 0, buf.Length);
                                if (n == 0) break;
                                foreach (var line in splitter.Push(buf, 0, n)) Handle(DeakoProtocol.Parse(line));
                            }
                            else Thread.Sleep(20);
                        }
                    }
                }
                catch (Exception e)
                {
                    var m = e.Message;
                    _main.Enqueue(() => Debug.LogWarning("[LightOrbs] Deako connection: " + m));
                }
                _main.Enqueue(() => Connected = false);
                if (!_running) break;
                Thread.Sleep(backoffMs);
                backoffMs = Math.Min(backoffMs * 2, 30000);
            }
        }

        void Handle(DeakoMessage m)
        {
            switch (m.Kind)
            {
                case DeakoMessageKind.DeviceFound:
                    var d = m.Device;
                    _main.Enqueue(() => { Devices[d.Uuid] = d; DeviceUpdated?.Invoke(d); });
                    break;
                case DeakoMessageKind.StateChange:
                    _main.Enqueue(() =>
                    {
                        if (m.Target == null || !Devices.TryGetValue(m.Target, out var dev)) return;
                        if (m.Power.HasValue) dev.Power = m.Power.Value;
                        if (m.Dim.HasValue) dev.Dim = m.Dim;
                        DeviceUpdated?.Invoke(dev);
                    });
                    break;
                case DeakoMessageKind.Error:
                    _main.Enqueue(() => Debug.LogWarning("[LightOrbs] Deako error " + m.ErrorCode + ": " + m.ErrorMessage));
                    break;
            }
        }

        void OnDestroy()
        {
            _running = false;
            try { _client?.Close(); } catch (Exception) { }
        }
    }
}
