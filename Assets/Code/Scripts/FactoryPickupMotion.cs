using UnityEngine;

namespace Cardboard
{
    internal struct FactoryPickupMotion
    {
        const float Duration = .36f;

        Pose origin;
        float remaining;

        public bool Active => remaining > 0f;

        public void Begin(Transform source)
        {
            origin = new Pose(source.position, source.rotation);
            remaining = Duration;
        }

        public Pose Advance(Vector3 position, Quaternion rotation, float dt)
        {
            if (!Active) return new Pose(position, rotation);

            remaining = Mathf.Max(0f, remaining - dt);
            float blend = Mathf.SmoothStep(0f, 1f, 1f - remaining / Duration);
            return new Pose(Vector3.Lerp(origin.position, position, blend),
                Quaternion.Slerp(origin.rotation, rotation, blend));
        }
    }
}
