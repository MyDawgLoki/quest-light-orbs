using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Pinch an orb from the palette, carry it, release with a flick to throw.
    /// Phase 2 uses the raw OVRHand pinch (TrackedHand). Swapping to Interaction SDK HandGrab is an option later.
    /// </summary>
    public class OrbInteractor : MonoBehaviour
    {
        public TrackedHand throwHand;            // usually the right hand
        public PalmPalette palette;
        public AimAssist aimAssist;
        public LightDirector director;
        public LampTargetStore targets;

        public float grabRadius = 0.05f;
        public float throwMultiplier = 1.6f;
        public float minThrowSpeed = 0.6f;

        LightOrb _held;

        void Update()
        {
            if (throwHand == null) return;

            if (_held == null && throwHand.PinchStarted && palette != null)
            {
                int slot = palette.SlotNear(throwHand.PinchPoint, grabRadius);
                if (slot >= 0) Spawn(palette.colors[slot]);
            }

            if (_held != null)
            {
                _held.transform.position = throwHand.PinchPoint;
                if (throwHand.PinchEnded || !throwHand.IsTracked) Release();
            }
        }

        void Spawn(Color c)
        {
            if (palette.orbPrefab == null) { Debug.LogWarning("[LightOrbs] PalmPalette.orbPrefab not set"); return; }
            _held = Instantiate(palette.orbPrefab, throwHand.PinchPoint, Quaternion.identity);
            _held.director = director;
            _held.targets = targets;
            _held.SetColor(c);
            _held.Hold();
            Feel.Instance?.Grab(throwHand.PinchPoint);
        }

        void Release()
        {
            var orb = _held; _held = null;
            Vector3 v = throwHand.Velocity * throwMultiplier;
            if (v.magnitude < minThrowSpeed)
            {
                Destroy(orb.gameObject); // gentle release = cancel
                return;
            }
            if (aimAssist != null) v = aimAssist.Adjust(orb.transform.position, v);
            orb.Launch(v);
            Feel.Instance?.Throw(orb.transform.position, v.magnitude);
        }
    }
}
