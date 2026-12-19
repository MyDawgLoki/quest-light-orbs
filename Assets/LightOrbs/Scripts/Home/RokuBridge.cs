using System;
using System.Collections;
using System.Collections.Generic;
using LightOrbs.Home.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace LightOrbs.Home
{
    /// <summary>
    /// Roku ECP over plain HTTP (port 8060). Keypress = empty-body POST /keypress/{Key}.
    /// Requires: TV Settings > System > Advanced system settings > Control by mobile apps = Enabled (default/permissive),
    /// Fast TV start ON (so PowerOn works from standby), Android cleartext HTTP allowed
    /// (usesCleartextTraffic in the manifest + Unity Player Settings "Allow downloads over HTTP" = Always allowed).
    /// </summary>
    public class RokuBridge : MonoBehaviour
    {
        public string defaultIp = "192.0.2.126";
        public int timeoutSeconds = 3;

        readonly Queue<(string ip, string key)> _queue = new Queue<(string ip, string key)>();
        bool _busy;

        public event Action<string, bool> KeySent; // key, success

        public void Keypress(string key) => Keypress(defaultIp, key);

        public void Keypress(string ip, string key)
        {
            if (string.IsNullOrEmpty(ip)) ip = defaultIp;
            if (!RokuProtocol.IsKnownKey(key)) { Debug.LogWarning("[LightOrbs] Unknown Roku key " + key); return; }
            _queue.Enqueue((ip, key));
            if (!_busy) StartCoroutine(Drain());
        }

        IEnumerator Drain()
        {
            _busy = true;
            while (_queue.Count > 0)
            {
                var (ip, key) = _queue.Dequeue();
                using (var req = new UnityWebRequest(RokuProtocol.KeypressUrl(ip, key), UnityWebRequest.kHttpVerbPOST))
                {
                    req.downloadHandler = new DownloadHandlerBuffer(); // no upload handler = empty body
                    req.timeout = timeoutSeconds;
                    yield return req.SendWebRequest();
                    bool ok = req.result == UnityWebRequest.Result.Success;
                    if (!ok) Debug.LogWarning("[LightOrbs] Roku " + key + " failed: " + req.error + " (HTTP " + req.responseCode + ")");
                    KeySent?.Invoke(key, ok);
                }
            }
            _busy = false;
        }

        public void QueryDeviceInfo(string ip, Action<RokuDeviceInfo> done) => StartCoroutine(QueryRoutine(string.IsNullOrEmpty(ip) ? defaultIp : ip, done));

        IEnumerator QueryRoutine(string ip, Action<RokuDeviceInfo> done)
        {
            using (var req = UnityWebRequest.Get(RokuProtocol.DeviceInfoUrl(ip)))
            {
                req.timeout = timeoutSeconds;
                yield return req.SendWebRequest();
                done?.Invoke(req.result == UnityWebRequest.Result.Success ? RokuProtocol.ParseDeviceInfo(req.downloadHandler.text) : null);
            }
        }
    }
}
