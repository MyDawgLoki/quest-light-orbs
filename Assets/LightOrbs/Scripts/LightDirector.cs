using System.Collections.Generic;
using LightOrbs.Home;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Single place that decides what a hit or gesture does: spawns virtual point lights that relight the
    /// room mesh (HighlightsAndShadows), and fans the same intent out to real devices on the LAN.
    /// </summary>
    public class LightDirector : MonoBehaviour
    {
        [Header("Virtual lights")]
        public int maxVirtualLights = 8;          // URP additional-light budget on Quest; keep small
        public float lightRange = 2.5f;
        public float lightIntensity = 2.5f;
        public float offsetFromSurface = 0.15f;

        [Header("Home devices (optional)")]
        public GoveeBridge govee;
        public RokuBridge roku;
        public DeakoBridge deako;
        public LampTargetStore targets;
        [Tooltip("Void gesture also powers off the TV.")]
        public bool voidTurnsOffTv = false;

        [Header("Passthrough dimming on void")]
        public PassthroughBootstrap passthrough;
        [Range(0, 1)] public float voidPassthroughOpacity = 0.15f;

        readonly Queue<Light> _lights = new Queue<Light>();
        public bool IsBlackout { get; private set; }

        public void OnOrbHit(Color color, Vector3 point, Vector3 normal, LampTarget target)
        {
            if (IsBlackout) Restore();
            Vector3 lightPos = target != null ? target.Position : point + normal * offsetFromSurface;
            SpawnVirtualLight(color, lightPos);
            Feel.Instance?.Hit(point, color);

            if (target == null) return;
            switch (target.data.Kind)
            {
                case LampKind.Govee:
                    if (govee != null) { govee.SetPower(target.data.deviceId, true); govee.SetColor(target.data.deviceId, color); }
                    break;
                case LampKind.Deako:
                    if (deako != null)
                    {
                        Color.RGBToHSV(color, out _, out _, out float v);
                        deako.SetState(target.data.deviceId, true, Mathf.Clamp(Mathf.RoundToInt(v * 100f), 10, 100));
                    }
                    break;
                case LampKind.Roku:
                    if (roku != null) roku.Keypress(target.data.deviceId, "PowerOn");
                    break;
            }
        }

        public Light SpawnVirtualLight(Color color, Vector3 pos)
        {
            while (_lights.Count >= maxVirtualLights)
            {
                var old = _lights.Dequeue();
                if (old != null) Destroy(old.gameObject);
            }
            var go = new GameObject("OrbLight");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = lightRange;
            l.intensity = lightIntensity;
            l.shadows = LightShadows.Soft; // HighlightsAndShadows uses shadows; VERIFY cost on Quest 3S, use None if heavy
            _lights.Enqueue(l);
            return l;
        }

        /// <summary>Void gesture: all virtual lights off, real lights off, passthrough dimmed.</summary>
        public void Blackout(Vector3 at)
        {
            IsBlackout = true;
            foreach (var l in _lights) if (l != null) l.enabled = false;
            if (passthrough != null) passthrough.SetPassthroughOpacity(voidPassthroughOpacity);
            ForEachTarget(t =>
            {
                switch (t.data.Kind)
                {
                    case LampKind.Govee: govee?.SetPower(t.data.deviceId, false); break;
                    case LampKind.Deako: deako?.SetState(t.data.deviceId, false, null); break;
                    case LampKind.Roku: if (voidTurnsOffTv) roku?.Keypress(t.data.deviceId, "PowerOff"); break;
                }
            });
            Feel.Instance?.Void(at);
        }

        public void Restore()
        {
            IsBlackout = false;
            foreach (var l in _lights) if (l != null) l.enabled = true;
            if (passthrough != null) passthrough.SetPassthroughOpacity(1f);
            ForEachTarget(t =>
            {
                switch (t.data.Kind)
                {
                    case LampKind.Govee: govee?.SetPower(t.data.deviceId, true); break;
                    case LampKind.Deako: deako?.SetState(t.data.deviceId, true, null); break;
                }
            });
            Feel.Instance?.Restore(Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        }

        void ForEachTarget(System.Action<LampTarget> a)
        {
            if (targets == null) return;
            foreach (var t in targets.Targets) if (t != null && !string.IsNullOrEmpty(t.data.deviceId)) a(t);
        }
    }
}
