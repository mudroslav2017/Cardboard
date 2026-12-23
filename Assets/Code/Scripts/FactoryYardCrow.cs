using UnityEngine;

namespace Cardboard
{
    // Two rigid paper poses, switched only on takeoff and landing.
    public sealed class FactoryYardCrow : MonoBehaviour
    {
        public GameObject perched, flying;
        public Transform otherPerch;
        [Min(0)] public float restSeconds = 6f;
        [Min(.1f)] public float flightSeconds = 4f;
        [Min(0)] public float altitude = 2f, delay;
        Vector3 home;
        Quaternion facing;
        float clock;

        void Start()
        {
            home = transform.position;
            facing = transform.rotation;
            clock = -delay;
        }

        void Update()
        {
            if (!otherPerch || !perched || !flying) return;
            clock += Time.deltaTime;
            if (clock < 0f) return;
            float leg = restSeconds + flightSeconds;
            float phase = Mathf.Repeat(clock, 2f * leg);
            bool returning = phase >= leg;
            if (returning) phase -= leg;
            bool airborne = phase >= restSeconds;
            if (flying.activeSelf != airborne)
            {
                perched.SetActive(!airborne);
                flying.SetActive(airborne);
            }
            float t = Mathf.Clamp01((phase - restSeconds) / flightSeconds);
            Vector3 from = returning ? otherPerch.position : home;
            Vector3 to = returning ? home : otherPerch.position;
            if (!airborne)
            {
                transform.SetPositionAndRotation(from, returning ? facing * Quaternion.Euler(0, 180, 0) : facing);
                return;
            }

            var p = Vector3.Lerp(from, to, t);
            p.y += 4f * altitude * t * (1f - t) + .32f;
            // The flight mesh is a top view with its beak along local Y.
            Vector3 tangent = to - from + Vector3.up * (4f * altitude * (1f - 2f * t));
            Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, tangent);
            Quaternion pose = normal.sqrMagnitude > .0001f ? Quaternion.LookRotation(normal, tangent) : facing;
            transform.SetPositionAndRotation(p, pose);
        }
    }
}
