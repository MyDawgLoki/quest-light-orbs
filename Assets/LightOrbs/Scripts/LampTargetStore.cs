using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace LightOrbs
{
    public enum LampKind { Virtual, Govee, Roku, Deako }

    /// <summary>One persisted target. deviceId = Govee IP, Roku IP, or Deako switch uuid.</summary>
    [Serializable]
    public class LampTargetData
    {
        public string anchorUuid;        // OVRSpatialAnchor.Uuid as string
        public string label;             // "Desk lamp", "Living room strip", "TV"
        public string kind = "virtual";  // virtual | govee | roku | deako
        public string deviceId;
        public float radius = 0.35f;     // hit radius in meters for AimAssist

        public LampKind Kind
        {
            get
            {
                switch ((kind ?? "").ToLowerInvariant())
                {
                    case "govee": return LampKind.Govee;
                    case "roku": return LampKind.Roku;
                    case "deako": return LampKind.Deako;
                    default: return LampKind.Virtual;
                }
            }
        }
    }

    [Serializable] class LampTargetFile { public List<LampTargetData> targets = new List<LampTargetData>(); }

    /// <summary>A target that is live in the scene (anchor localized).</summary>
    public class LampTarget : MonoBehaviour
    {
        public LampTargetData data;
        public OVRSpatialAnchor anchor;
        public Vector3 Position => transform.position;
    }

    /// <summary>
    /// Persists lamp targets as Meta spatial anchors (local storage) plus a JSON sidecar
    /// (Application.persistentDataPath/lamp_targets.json) holding label/kind/deviceId.
    /// Uses the async OVRSpatialAnchor API (WhenLocalizedAsync, SaveAnchorAsync, LoadUnboundAnchorsAsync,
    /// UnboundAnchor.LocalizeAsync/TryGetPose/BindTo, EraseAnchorAsync), all verified in Core SDK v210 source.
    /// </summary>
    public class LampTargetStore : MonoBehaviour
    {
        [Tooltip("Optional visual for each target (small ring). Must not have an OVRSpatialAnchor on it.")]
        public GameObject targetVisualPrefab;

        public readonly List<LampTarget> Targets = new List<LampTarget>();
        public event Action<LampTarget> TargetAdded;

        string FilePath => Path.Combine(Application.persistentDataPath, "lamp_targets.json");
        LampTargetFile _file = new LampTargetFile();

        async void Start()
        {
            LoadJson();
            try { await LoadAnchorsAsync(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void LoadJson()
        {
            try
            {
                if (File.Exists(FilePath)) _file = JsonUtility.FromJson<LampTargetFile>(File.ReadAllText(FilePath)) ?? new LampTargetFile();
            }
            catch (Exception e) { Debug.LogWarning("[LightOrbs] lamp_targets.json unreadable: " + e.Message); _file = new LampTargetFile(); }
        }

        void SaveJson() => File.WriteAllText(FilePath, JsonUtility.ToJson(_file, true));

        GameObject MakeTargetObject(string name, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("LampTarget " + name);
            go.transform.SetPositionAndRotation(pos, rot);
            if (targetVisualPrefab != null) Instantiate(targetVisualPrefab, go.transform, false);
            return go;
        }

        /// <summary>Place a new target where the user points/pinches, then persist it.</summary>
        public async Task<LampTarget> CreateTargetAsync(Vector3 position, Quaternion rotation, string label, LampKind kind, string deviceId)
        {
            var go = MakeTargetObject(label, position, rotation);
            var anchor = go.AddComponent<OVRSpatialAnchor>();
            bool ok = await anchor.WhenLocalizedAsync();
            if (!ok) { Debug.LogError("[LightOrbs] Anchor failed to localize"); Destroy(go); return null; }

            var save = await anchor.SaveAnchorAsync();
            if (!save.Success) { Debug.LogError("[LightOrbs] Anchor save failed: " + save.Status); Destroy(go); return null; }

            var data = new LampTargetData { anchorUuid = anchor.Uuid.ToString(), label = label, kind = kind.ToString().ToLowerInvariant(), deviceId = deviceId };
            _file.targets.Add(data);
            SaveJson();
            return Register(go, anchor, data);
        }

        LampTarget Register(GameObject go, OVRSpatialAnchor anchor, LampTargetData data)
        {
            var t = go.AddComponent<LampTarget>();
            t.data = data; t.anchor = anchor;
            Targets.Add(t);
            TargetAdded?.Invoke(t);
            return t;
        }

        async Task LoadAnchorsAsync()
        {
            var uuids = new List<Guid>();
            foreach (var t in _file.targets) if (Guid.TryParse(t.anchorUuid, out var g)) uuids.Add(g);
            if (uuids.Count == 0) return;

            var unbound = new List<OVRSpatialAnchor.UnboundAnchor>();
            var result = await OVRSpatialAnchor.LoadUnboundAnchorsAsync(uuids, unbound);
            if (!result.Success) { Debug.LogWarning("[LightOrbs] LoadUnboundAnchorsAsync failed: " + result.Status); return; }

            foreach (var u in result.Value)
            {
                bool localized = await u.LocalizeAsync();
                if (!localized) { Debug.LogWarning("[LightOrbs] Anchor " + u.Uuid + " did not localize (different room?)"); continue; }
                var data = _file.targets.FirstOrDefault(d => d.anchorUuid == u.Uuid.ToString());
                if (data == null) continue;
                u.TryGetPose(out var pose);
                var go = MakeTargetObject(data.label, pose.position, pose.rotation);
                var anchor = go.AddComponent<OVRSpatialAnchor>();
                u.BindTo(anchor);
                Register(go, anchor, data);
            }
        }

        public async Task DeleteTargetAsync(LampTarget t)
        {
            if (t == null) return;
            if (t.anchor != null) await t.anchor.EraseAnchorAsync();
            _file.targets.RemoveAll(d => d.anchorUuid == t.data.anchorUuid);
            SaveJson();
            Targets.Remove(t);
            Destroy(t.gameObject);
        }

        public LampTarget Nearest(Vector3 p, float maxDist)
        {
            LampTarget best = null; float bestD = maxDist;
            foreach (var t in Targets)
            {
                if (t == null) continue;
                float d = Vector3.Distance(p, t.Position);
                if (d <= bestD) { bestD = d; best = t; }
            }
            return best;
        }
    }
}
