using UnityEngine;

namespace Cardboard
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FactorySharedGearIntake : MonoBehaviour
    {
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] FactoryGearConveyor[] conveyors;

        readonly Collider[] contents = new Collider[96];
        BoxCollider intakeVolume;

        void Awake() => intakeVolume = GetComponent<BoxCollider>();

        void FixedUpdate()
        {
            if (!game || game.MultiplayerPrototype) return;

            int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(intakeVolume.center),
                intakeVolume.size * .5f, contents, transform.rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = contents[i];
                var body = hit.attachedRigidbody;
                if (!body || body.isKinematic || hit.gameObject != body.gameObject ||
                    !body.TryGetComponent(out FactoryPhysicsProp gear) || !gear.workbenchPart ||
                    gear.IsHeld || gear.Packed || body.linearVelocity.y > 1f) continue;

                Route(body);
            }
        }

        void Route(Rigidbody body)
        {
            Vector3 position = transform.InverseTransformPoint(body.worldCenterOfMass);
            Vector3 outlet = default;
            float nearest = float.PositiveInfinity;
            foreach (var conveyor in conveyors)
            {
                if (!conveyor || !conveyor.isActiveAndEnabled) continue;
                Vector3 mouth = transform.InverseTransformPoint(conveyor.transform.position);
                float distance = Mathf.Abs(mouth.x - position.x);
                if (distance >= nearest) continue;
                nearest = distance;
                outlet = mouth;
            }
            if (float.IsPositiveInfinity(nearest)) return;

            // Line up between the rims before feeding into the conveyor.
            Vector3 target = outlet;
            target.z += nearest > .32f ? -.56f : .32f;
            Vector3 error = target - position;
            error.y = 0f;
            Vector3 velocity = transform.InverseTransformDirection(body.linearVelocity);
            velocity.y = 0f;
            Vector3 desired = Vector3.ClampMagnitude(error * 5f, 2.8f);
            Vector3 force = Vector3.ClampMagnitude((desired - velocity) * 20f, 55f);
            body.AddForce(transform.TransformDirection(force), ForceMode.Acceleration);
        }
    }
}
