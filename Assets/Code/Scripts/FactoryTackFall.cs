using UnityEngine;

namespace Cardboard
{
    internal sealed class FactoryTackFall : MonoBehaviour
    {
        const float RespawnDelay = 2.6f;
        CardboardRunner worker;
        CharacterController controller;
        Rigidbody fallenBody;
        Vector3 standingPosition, lookBack;
        Quaternion standingRotation;
        bool puppetWasVisible;
        float respawnAt;

        internal bool Active => fallenBody;

        internal void Launch(CardboardRunner target, Vector3 mine)
        {
            worker = target;
            controller = GetComponent<CharacterController>();
            if (TryGetComponent(out FactoryWorkerImpact reaction)) reaction.ResetReaction();
            standingPosition = transform.position;
            standingRotation = transform.rotation;
            Vector3 away = Vector3.ProjectOnPlane(standingPosition - mine, Vector3.up);
            if (away.sqrMagnitude < .01f) away = transform.forward;
            away.Normalize();
            Vector3 facing = Camera.main ? Camera.main.transform.forward : transform.forward;
            lookBack = -Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
            if (lookBack.sqrMagnitude < .1f) lookBack = -transform.forward;

            controller.enabled = false;
            if (worker.puppet)
            {
                worker.Pose(0f, 0f);
                puppetWasVisible = worker.puppet.gameObject.activeSelf;
                worker.puppet.gameObject.SetActive(true);
            }
            var dummy = new GameObject("Falling cardboard body");
            dummy.transform.SetPositionAndRotation(standingPosition, standingRotation);
            var shape = dummy.AddComponent<CapsuleCollider>();
            shape.center = controller.center;
            shape.height = controller.height;
            shape.radius = controller.radius;
            fallenBody = dummy.AddComponent<Rigidbody>();
            fallenBody.mass = 3.8f;
            fallenBody.interpolation = RigidbodyInterpolation.Interpolate;
            fallenBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            fallenBody.linearVelocity = Vector3.up * 6.7f + away * 1.6f;
            fallenBody.angularVelocity = Vector3.Cross(Vector3.up, away) * 5.2f + Vector3.up * 1.3f;
            respawnAt = Time.time + RespawnDelay;
        }

        void LateUpdate()
        {
            if (!Active) return;
            transform.SetPositionAndRotation(fallenBody.transform.position, fallenBody.transform.rotation);
            var game = CardboardFactoryGame.Instance;
            if (worker.isPlayer && game && !game.MultiplayerPrototype && !game.MenuActive && Time.time >= respawnAt)
            {
                ResetFall();
                var lens = Camera.main;
                if (lens && lens.TryGetComponent(out CardboardCamera view)) view.RefreshPlayerPose(0f);
            }
        }

        internal void View(out Vector3 position, out Quaternion rotation)
        {
            Vector3 subject = fallenBody.transform.TransformPoint(controller.center);
            Vector3 offset = (lookBack + Vector3.Cross(Vector3.up, lookBack) * .38f) * 2.65f + Vector3.up * 1.16f;
            position = subject + offset;
            if (Physics.Linecast(subject, position, out var obstruction, 1 << 8, QueryTriggerInteraction.Ignore))
                position = obstruction.point - offset.normalized * .17f;
            rotation = Quaternion.LookRotation(subject - position);
        }

        internal void ResetFall()
        {
            if (!Active) return;
            fallenBody.gameObject.SetActive(false);
            Destroy(fallenBody.gameObject);
            fallenBody = null;
            transform.rotation = standingRotation;
            worker.PlaceAtWorkAnchor(standingPosition, true);
            if (worker.puppet) worker.puppet.gameObject.SetActive(puppetWasVisible);
        }

        void OnDestroy()
        {
            if (fallenBody) Destroy(fallenBody.gameObject);
        }
    }
}
