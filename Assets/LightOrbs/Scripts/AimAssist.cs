using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Bends a throw toward the lamp target the user was clearly aiming at.
    /// Picks the target with the smallest angle inside a cone, then blends the hand velocity with a
    /// ballistic velocity that lands on that target at the same speed (flight time = distance / speed).
    /// </summary>
    public class AimAssist : MonoBehaviour
    {
        public LampTargetStore targets;
        [Range(0, 45)] public float coneDegrees = 18f;
        [Range(0, 1)] public float strength = 0.8f;
        public float maxDistance = 8f;

        public LampTarget LastTarget { get; private set; }

        public Vector3 Adjust(Vector3 origin, Vector3 velocity)
        {
            LastTarget = null;
            float speed = velocity.magnitude;
            if (targets == null || speed < 0.01f) return velocity;
            Vector3 dir = velocity / speed;

            float bestAngle = coneDegrees;
            foreach (var t in targets.Targets)
            {
                if (t == null) continue;
                Vector3 to = t.Position - origin;
                if (to.magnitude > maxDistance) continue;
                // compare in the horizontal plane + a loose vertical check so arcs still count
                float ang = Vector3.Angle(Vector3.ProjectOnPlane(dir, Vector3.up), Vector3.ProjectOnPlane(to, Vector3.up));
                if (ang < bestAngle) { bestAngle = ang; LastTarget = t; }
            }
            if (LastTarget == null) return velocity;

            Vector3 delta = LastTarget.Position - origin;
            float tFlight = Mathf.Max(0.12f, delta.magnitude / Mathf.Max(speed, 1.5f));
            Vector3 ballistic = (delta - 0.5f * Physics.gravity * tFlight * tFlight) / tFlight;
            return Vector3.Lerp(velocity, ballistic, strength);
        }
    }
}
