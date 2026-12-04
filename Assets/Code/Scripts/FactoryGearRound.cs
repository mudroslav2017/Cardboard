using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cardboard
{
    internal sealed class FactoryGearRound : MonoBehaviour
    {
        const float Speed = 38f;
        const float Spin = 1340f;
        // A shot can cross the dispatch hall twice before the final hit.
        const float Lifetime = 3f;
        const float PropImpulse = 4.8f;
        const float BounceClearance = .002f;
        const float ImpactClearance = .095f;
        const int Mask = Physics.DefaultRaycastLayers & ~((1 << 9) | (1 << 10) | (1 << CardboardMarkerHand.HandLayer));
        static readonly Vector3 Extents = new Vector3(FactoryProductionPiece.LauncherRadius,
            FactoryProductionPiece.LauncherHalfThickness, FactoryProductionPiece.LauncherRadius);
        static readonly Quaternion FlatPose = Quaternion.Euler(90f, 0f, 0f);

        readonly RaycastHit[] hits = new RaycastHit[40];
        readonly HashSet<CardboardRunner> clipped = new HashSet<CardboardRunner>();
        FactoryGearLauncher launcher;
        CardboardRunner owner;
        TrailRenderer trail;
        Vector3 direction;
        Quaternion flightRotation, flatRotation;
        float age, startingSpin;
        bool stopped, bounced;

        internal static FactoryGearRound Launch(FactoryGearLauncher launcher, Vector3 position, Quaternion heading,
            float startingSpin, Mesh mesh, Material blockout, Material trailMaterial)
        {
            var node = new GameObject("Flying cardboard gear");
            Quaternion flat = heading * FlatPose;
            node.transform.SetPositionAndRotation(position, flat * Quaternion.AngleAxis(startingSpin, Vector3.forward));
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { blockout, blockout };
            CardboardSurface.Configure(renderer);
            var shot = node.AddComponent<FactoryGearRound>();
            shot.launcher = launcher;
            shot.owner = CardboardRunner.Player;
            shot.flightRotation = heading;
            shot.flatRotation = flat;
            shot.startingSpin = startingSpin;
            shot.direction = heading * Vector3.forward;

            shot.trail = CreateTrail(node.transform, trailMaterial);
            return shot;
        }

        static TrailRenderer CreateTrail(Transform parent, Material material)
        {
            var node = CardboardArt.Group("Beige gear trail", parent, Vector3.zero);
            var trail = node.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = material;
            trail.startColor = new Color(.89f, .76f, .57f, .78f);
            trail.endColor = new Color(.89f, .76f, .57f, 0f);
            trail.startWidth = .075f;
            trail.endWidth = 0f;
            trail.minVertexDistance = .045f;
            trail.time = .125f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return trail;
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        internal void Step(float dt)
        {
            if (stopped) return;
            if (!launcher || age >= Lifetime)
            {
                StopFlight();
                return;
            }
            float distance = Speed * dt;
            Vector3 position = transform.position;
            while (distance > 0f && TryHitSurface(position, distance, out var hit))
            {
                position += direction * hit.distance;
                Vector3 contact = hit.distance > 0f ? hit.point : position;
                if (hit.rigidbody && !hit.rigidbody.isKinematic)
                    hit.rigidbody.AddForceAtPosition(direction * PropImpulse, contact, ForceMode.Impulse);
                trail.AddPosition(position);
                Vector3 normal = hit.normal.normalized;
                if (Vector3.Dot(direction, normal) > 0f) normal = -normal;
                if (bounced)
                {
                    // Keep the burst out of decorative wall sheets that can stand in front of the collider.
                    float depthToCenter = Mathf.Max(0f, Vector3.Dot(position - contact, normal));
                    Vector3 burst = contact + normal * (depthToCenter + ImpactClearance) - direction * .06f;
                    launcher.EmitSawdust(burst, normal, surfaceHit: true);
                    transform.position = position;
                    StopFlight();
                    return;
                }

                direction = Vector3.Reflect(direction, normal).normalized;
                Vector3 up = Vector3.Reflect(flightRotation * Vector3.up, normal);
                flightRotation = Quaternion.LookRotation(direction, up);
                flatRotation = flightRotation * FlatPose;
                bounced = true;

                // Begin the reflected sweep just outside the surface and spend the rest of the same step.
                position += normal * BounceClearance;
                distance -= hit.distance;
            }
            age += dt;
            transform.SetPositionAndRotation(position + direction * distance,
                flatRotation * Quaternion.AngleAxis(SpinAt(age), Vector3.forward));
        }

        bool TryHitSurface(Vector3 origin, float distance, out RaycastHit surface)
        {
            int count = Physics.BoxCastNonAlloc(origin, Extents, direction, hits, flightRotation,
                distance, Mask, QueryTriggerInteraction.Ignore);
            if (count > 1) System.Array.Sort(hits, 0, count, DistanceOrder);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider.transform.IsChildOf(launcher.transform) ||
                    (owner && hit.collider.transform.IsChildOf(owner.transform))) continue;
                var worker = hit.collider.GetComponentInParent<CardboardRunner>();
                if (!worker)
                {
                    surface = hit;
                    return true;
                }
                if (worker.isPlayer || !clipped.Add(worker)) continue;
                if (hit.collider.TryGetComponent(out CardboardDrawingSurface sheet))
                    launcher.MarkImpact(sheet, hit.distance > 0f ? hit.point : origin);
                if (worker.TryGetComponent(out FactoryWorkerImpact impact)) impact.ReceiveGearImpact(direction);
            }
            surface = default;
            return false;
        }

        float SpinAt(float time) => startingSpin + time * Spin;

        void StopFlight()
        {
            stopped = true;
            enabled = false;
            GetComponent<MeshRenderer>().enabled = false;
            trail.emitting = false;
            Destroy(gameObject, trail.time);
        }

        static readonly IComparer<RaycastHit> DistanceOrder =
            Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        void OnDestroy()
        {
            if (launcher) launcher.Forget(this);
        }
    }
}
