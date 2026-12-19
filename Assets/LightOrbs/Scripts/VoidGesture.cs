using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// "Black hole": bring both hands together and crush them into fists, hold briefly -> blackout.
    /// After a blackout, throw both open hands wide apart -> restore.
    /// Thresholds are first guesses; tune on device.
    /// </summary>
    public class VoidGesture : MonoBehaviour
    {
        public TrackedHand left, right;
        public LightDirector director;
        public GameObject voidVisualPrefab;      // optional black sphere / swirl

        public float fistThreshold = 0.75f;
        public float closeDistance = 0.16f;
        public float holdSeconds = 0.45f;
        public float openDistance = 0.65f;
        public float openThreshold = 0.25f;

        float _held;
        GameObject _visual;

        void Update()
        {
            if (left == null || right == null || director == null || !left.IsTracked || !right.IsTracked) { _held = 0; ShowVisual(false, Vector3.zero, 0); return; }
            Vector3 mid = (left.PalmPosition + right.PalmPosition) * 0.5f;
            float dist = Vector3.Distance(left.PalmPosition, right.PalmPosition);

            if (!director.IsBlackout)
            {
                bool crushing = dist < closeDistance && left.FistAmount() > fistThreshold && right.FistAmount() > fistThreshold;
                _held = crushing ? _held + Time.deltaTime : 0f;
                ShowVisual(_held > 0, mid, _held / holdSeconds);
                if (_held >= holdSeconds) { _held = 0; ShowVisual(false, mid, 0); director.Blackout(mid); }
            }
            else if (dist > openDistance && left.FistAmount() < openThreshold && right.FistAmount() < openThreshold)
            {
                director.Restore();
            }
        }

        void ShowVisual(bool on, Vector3 at, float t)
        {
            if (voidVisualPrefab == null) return;
            if (on && _visual == null) _visual = Instantiate(voidVisualPrefab);
            if (_visual == null) return;
            _visual.SetActive(on);
            if (on) { _visual.transform.position = at; _visual.transform.localScale = Vector3.one * Mathf.Lerp(0.02f, 0.12f, Mathf.Clamp01(t)); }
        }
    }
}
