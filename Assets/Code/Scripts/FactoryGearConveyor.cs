using UnityEngine;

namespace Cardboard
{
    public sealed class FactoryGearConveyor : MonoBehaviour
    {
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] Transform[] rollers;
        [SerializeField] float feedLength, beltLength, beltDrop;
        const float SpeedMultiplier = .5f;
        const float FeedSpeed = 1.35f * SpeedMultiplier;
        const float BeltSpeed = 1.65f * SpeedMultiplier;
        const float RollerRotationMultiplier = .8f;
        const float Radius = .066f;
        readonly Collider[] contacts = new Collider[96];

        void FixedUpdate()
        {
            if (!game || game.MultiplayerPrototype) return;
            Vector3 center = transform.TransformPoint(new Vector3(0, .34f - beltDrop / 2f, (beltLength - feedLength) / 2f));
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(.73f, .52f + beltDrop / 2f, (beltLength + feedLength) / 2f),
                contacts, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                var body = hit.attachedRigidbody;
                if (!body || body.isKinematic || hit.gameObject != body.gameObject ||
                    !body.TryGetComponent(out FactoryPhysicsProp gear) || !gear.workbenchPart || gear.IsHeld || gear.Packed) continue;

                Vector3 local = transform.InverseTransformPoint(body.worldCenterOfMass);
                float height = -beltDrop * Mathf.Clamp01(local.z / beltLength);
                if (Mathf.Abs(local.x) > .71f || local.z < -feedLength - .10f || local.z > beltLength + .04f ||
                    local.y < height - .04f || local.y > height + .6f || body.linearVelocity.y > 1f) continue;
                Vector3 velocity = transform.InverseTransformDirection(body.linearVelocity);
                float lateral = Mathf.Clamp(-local.x * 5f, -1.6f, 1.6f);
                float forward = local.z < 0f ? FeedSpeed : BeltSpeed;
                var drive = new Vector3(lateral - velocity.x, 0, forward - velocity.z);
                body.AddForce(transform.TransformDirection(Vector3.ClampMagnitude(drive * 24f, 55f)), ForceMode.Acceleration);
            }
        }

        void Update()
        {
            if (!game || game.MultiplayerPrototype) return;
            float angle = BeltSpeed * RollerRotationMultiplier / Radius * Mathf.Rad2Deg * Time.deltaTime;
            foreach (var roller in rollers) roller.Rotate(Vector3.up, angle, Space.Self);
        }
    }
}
