using System.Collections.Generic;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Palm-up menu: when the palette hand faces up, a small arc of colored orbs floats above the palm.
    /// The other hand pinches one to pull a fresh orb (OrbInteractor does the grab).
    /// </summary>
    public class PalmPalette : MonoBehaviour
    {
        public TrackedHand paletteHand;          // usually the left hand
        public LightOrb orbPrefab;
        public Color[] colors = { new Color(1f, 0.55f, 0.15f), Color.red, Color.green, new Color(0.2f, 0.5f, 1f), new Color(0.7f, 0.3f, 1f), Color.white };
        [Tooltip("dot(palmNormal, up) needed to open the palette.")]
        public float openThreshold = 0.65f;
        public float arcRadius = 0.09f, heightAbovePalm = 0.07f, slotScale = 0.035f;

        public readonly List<Transform> Slots = new List<Transform>();
        public bool IsOpen { get; private set; }

        void Start()
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var slot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(slot.GetComponent<Collider>());
                slot.name = "PaletteSlot " + i;
                slot.transform.SetParent(transform, false);
                slot.transform.localScale = Vector3.one * slotScale;
                var r = slot.GetComponent<Renderer>();
                r.material.color = colors[i];
                r.material.EnableKeyword("_EMISSION");
                r.material.SetColor("_EmissionColor", colors[i] * 1.5f);
                slot.SetActive(false);
                Slots.Add(slot.transform);
            }
        }

        void Update()
        {
            bool open = paletteHand != null && paletteHand.IsTracked && Vector3.Dot(paletteHand.PalmNormal, Vector3.up) > openThreshold;
            if (open != IsOpen) { IsOpen = open; foreach (var s in Slots) s.gameObject.SetActive(open); }
            if (!open) return;

            var center = paletteHand.PalmPosition + Vector3.up * heightAbovePalm;
            var head = Camera.main != null ? Camera.main.transform : null;
            Vector3 right = head != null ? Vector3.ProjectOnPlane(head.right, Vector3.up).normalized : Vector3.right;
            Vector3 fwd = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized : Vector3.forward;
            int n = Slots.Count;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(-70f, 70f, n == 1 ? 0.5f : i / (float)(n - 1)) * Mathf.Deg2Rad;
                Slots[i].position = center + right * Mathf.Sin(a) * arcRadius - fwd * (Mathf.Cos(a) * arcRadius * 0.5f);
            }
        }

        /// <summary>Index of the slot within radius of a point, or -1.</summary>
        public int SlotNear(Vector3 p, float radius)
        {
            if (!IsOpen) return -1;
            int best = -1; float bestD = radius;
            for (int i = 0; i < Slots.Count; i++)
            {
                float d = Vector3.Distance(p, Slots[i].position);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }
}
