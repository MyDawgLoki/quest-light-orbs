using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// A glowing orb. Prefab: Sphere (scale ~0.07) + SphereCollider + Rigidbody (useGravity on, interpolate)
    /// + this script + an emissive URP Lit material + optional child Point Light (small range).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class LightOrb : MonoBehaviour
    {
        public Color color = Color.white;
        public Renderer bodyRenderer;
        public Light glow;
        public float lifetime = 6f;

        [HideInInspector] public LightDirector director;
        [HideInInspector] public LampTargetStore targets;

        Rigidbody _rb;
        bool _flying, _done;
        float _launchTime;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<Renderer>();
            if (glow == null) glow = GetComponentInChildren<Light>();
        }

        public void SetColor(Color c)
        {
            color = c;
            if (bodyRenderer != null)
            {
                var m = bodyRenderer.material; // instance
                m.color = c;
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 2f); // URP Lit emission property
            }
            if (glow != null) glow.color = c;
        }

        /// <summary>Held in the hand: kinematic, follows the pinch.</summary>
        public void Hold()
        {
            _flying = false;
            _rb.isKinematic = true;
        }

        public void Launch(Vector3 velocity)
        {
            _rb.isKinematic = false;
            _rb.linearVelocity = velocity; // Unity 6 name (was .velocity)
            _flying = true;
            _launchTime = Time.time;
        }

        void FixedUpdate()
        {
            if (!_flying || _done) return;
            if (Time.time - _launchTime > lifetime) { Destroy(gameObject); return; }
            // Mid-air proximity hit on an anchored lamp target (targets have no colliders).
            if (targets != null)
            {
                var t = targets.Nearest(transform.position, 1f);
                if (t != null && Vector3.Distance(transform.position, t.Position) <= t.data.radius)
                {
                    Finish(transform.position, -_rb.linearVelocity.normalized, t);
                }
            }
        }

        void OnCollisionEnter(Collision c)
        {
            if (!_flying || _done) return;
            var contact = c.GetContact(0);
            LampTarget t = targets != null ? targets.Nearest(contact.point, 0.6f) : null;
            if (t != null && Vector3.Distance(contact.point, t.Position) > t.data.radius) t = null;
            Finish(contact.point, contact.normal, t);
        }

        void Finish(Vector3 point, Vector3 normal, LampTarget target)
        {
            _done = true;
            if (director != null) director.OnOrbHit(color, point, normal, target);
            Destroy(gameObject);
        }
    }
}
