using System.Collections.Generic;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Thin wrapper over OVRHand + OVRSkeleton: pinch state, pinch point, palm pose, smoothed velocity.
    /// Add one per hand on the OVRHandPrefab objects under the OVRCameraRig hand anchors.
    /// OVRHand.GetFingerPinchStrength / IsTracked / IsDataHighConfidence and OVRSkeleton.Bones/IsInitialized
    /// verified in Core SDK v210.
    /// </summary>
    public class TrackedHand : MonoBehaviour
    {
        public OVRHand hand;
        public OVRSkeleton skeleton;
        public bool isLeft;

        [Tooltip("Pinch strength to start / end a grab (hysteresis).")]
        public float pinchOn = 0.85f, pinchOff = 0.55f;

        [Tooltip("Flip (-1) if the palm menu appears when the palm faces DOWN.")]
        public float palmNormalSign = 1f;

        const int VelocitySamples = 6;
        readonly Queue<(Vector3 p, float t)> _hist = new Queue<(Vector3 p, float t)>();

        public bool IsTracked => hand != null && hand.IsTracked && hand.IsDataHighConfidence;
        public bool IsPinching { get; private set; }
        public bool PinchStarted { get; private set; }
        public bool PinchEnded { get; private set; }
        public Vector3 PinchPoint { get; private set; }
        public Vector3 PalmPosition { get; private set; }
        public Vector3 PalmNormal { get; private set; }   // points out of the palm
        public Vector3 Velocity { get; private set; }

        Transform _thumbTip, _indexTip, _palm, _wrist;

        void Reset() { hand = GetComponent<OVRHand>(); skeleton = GetComponent<OVRSkeleton>(); }

        void Update()
        {
            PinchStarted = PinchEnded = false;
            if (!IsTracked)
            {
                if (IsPinching) { IsPinching = false; PinchEnded = true; }
                _hist.Clear();
                return;
            }
            CacheBones();

            float s = hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
            if (!IsPinching && s >= pinchOn) { IsPinching = true; PinchStarted = true; }
            else if (IsPinching && s <= pinchOff) { IsPinching = false; PinchEnded = true; }

            PinchPoint = (_thumbTip != null && _indexTip != null) ? (_thumbTip.position + _indexTip.position) * 0.5f : transform.position;
            if (_palm != null)
            {
                PalmPosition = _palm.position;
                // VERIFY: which local axis of the palm bone points out of the palm on the OpenXR hand skeleton.
                // Start with this guess and flip palmNormalSign in the Inspector if the palette shows palm-down.
                PalmNormal = (isLeft ? 1f : -1f) * palmNormalSign * _palm.up;
            }
            else { PalmPosition = transform.position; PalmNormal = -transform.up; }

            float now = Time.time;
            _hist.Enqueue((PinchPoint, now));
            while (_hist.Count > VelocitySamples) _hist.Dequeue();
            if (_hist.Count >= 2)
            {
                var arr = _hist.ToArray();
                float dt = arr[arr.Length - 1].t - arr[0].t;
                Velocity = dt > 1e-4f ? (arr[arr.Length - 1].p - arr[0].p) / dt : Vector3.zero;
            }
        }

        /// <summary>0 = open, 1 = fist. Uses middle/ring/pinky pinch strength as a cheap curl proxy.</summary>
        public float FistAmount()
        {
            if (!IsTracked) return 0;
            return (hand.GetFingerPinchStrength(OVRHand.HandFinger.Middle)
                  + hand.GetFingerPinchStrength(OVRHand.HandFinger.Ring)
                  + hand.GetFingerPinchStrength(OVRHand.HandFinger.Pinky)) / 3f;
        }

        void CacheBones()
        {
            if (_indexTip != null || skeleton == null || !skeleton.IsInitialized) return;
            // BoneId values overlap between the legacy OVR skeleton (Hand_*) and the OpenXR one (XRHand_*),
            // so pick the set from the skeleton type. Core SDK defaults to the OpenXR hand skeleton.
            var type = skeleton.GetSkeletonType();
            bool legacy = type == OVRSkeleton.SkeletonType.HandLeft || type == OVRSkeleton.SkeletonType.HandRight;
            if (legacy)
            {
                _thumbTip = Find(OVRSkeleton.BoneId.Hand_ThumbTip);
                _indexTip = Find(OVRSkeleton.BoneId.Hand_IndexTip);
                _wrist = Find(OVRSkeleton.BoneId.Hand_WristRoot);
                _palm = null; // legacy skeleton has no palm bone
            }
            else
            {
                _thumbTip = Find(OVRSkeleton.BoneId.XRHand_ThumbTip);
                _indexTip = Find(OVRSkeleton.BoneId.XRHand_IndexTip);
                _palm = Find(OVRSkeleton.BoneId.XRHand_Palm);
                _wrist = Find(OVRSkeleton.BoneId.XRHand_Wrist);
            }
            if (_palm == null) _palm = _wrist;
        }

        Transform Find(OVRSkeleton.BoneId id)
        {
            var bones = skeleton.Bones;
            if (bones == null) return null;
            foreach (var b in bones) if (b.Id == id) return b.Transform;
            return null;
        }
    }
}
