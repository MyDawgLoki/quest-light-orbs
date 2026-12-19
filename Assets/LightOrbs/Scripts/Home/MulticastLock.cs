using System;
using UnityEngine;

namespace LightOrbs.Home
{
    /// <summary>
    /// Android drops incoming multicast/broadcast packets unless the app holds a WifiManager.MulticastLock.
    /// Needed for Govee scan replies (and mDNS). Requires CHANGE_WIFI_MULTICAST_STATE in the manifest.
    /// No-op in the Editor and on non-Android platforms.
    /// API: android.net.wifi.WifiManager#createMulticastLock(String), MulticastLock#setReferenceCounted/acquire/release/isHeld.
    /// </summary>
    public sealed class MulticastLock : IDisposable
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject _lock;
#endif
        public bool IsHeld
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _lock != null && _lock.Call<bool>("isHeld");
#else
                return false;
#endif
            }
        }

        public static MulticastLock Acquire(string tag = "LightOrbs")
        {
            var m = new MulticastLock();
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var context = activity.Call<AndroidJavaObject>("getApplicationContext"))
                using (var wifi = context.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    m._lock = wifi.Call<AndroidJavaObject>("createMulticastLock", tag);
                    m._lock.Call("setReferenceCounted", false);
                    m._lock.Call("acquire");
                }
                Debug.Log("[LightOrbs] Multicast lock acquired");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LightOrbs] Could not acquire multicast lock: " + e.Message);
            }
#endif
            return m;
        }

        public void Dispose()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_lock != null)
            {
                try { if (_lock.Call<bool>("isHeld")) _lock.Call("release"); } catch (Exception) { }
                _lock.Dispose();
                _lock = null;
            }
#endif
        }
    }
}
