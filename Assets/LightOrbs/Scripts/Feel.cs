using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Juice hooks: sounds + small visual pulses. Bare hands have no haptics, so this is audio/visual only.
    /// Stubbed: assign AudioClips in the Inspector; everything is optional and null-safe.
    /// </summary>
    public class Feel : MonoBehaviour
    {
        public static Feel Instance { get; private set; }

        public AudioSource source;            // spatial blend 1 recommended
        public AudioClip grabClip, throwClip, hitClip, deviceAckClip, voidClip, restoreClip;
        [Range(0, 1)] public float volume = 0.8f;

        void Awake()
        {
            Instance = this;
            if (source == null) source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
        }

        void PlayAt(AudioClip clip, Vector3 pos, float vol = 1f)
        {
            if (clip == null) return;
            AudioSource.PlayClipAtPoint(clip, pos, volume * vol);
        }

        public void Grab(Vector3 at) => PlayAt(grabClip, at, 0.6f);
        public void Throw(Vector3 at, float speed) => PlayAt(throwClip, at, Mathf.Clamp01(speed / 4f));
        public void Hit(Vector3 at, Color c) => PlayAt(hitClip, at);
        public void DeviceAck(Vector3 at) => PlayAt(deviceAckClip, at, 0.5f);
        public void Void(Vector3 at) => PlayAt(voidClip, at);
        public void Restore(Vector3 at) => PlayAt(restoreClip, at);
        // TODO(Phase 6): particle bursts, orb trails, screen-space ripple on void.
    }
}
