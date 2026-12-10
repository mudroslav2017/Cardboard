using UnityEngine;

namespace Cardboard
{
    [DisallowMultipleComponent]
    internal sealed class FactoryWorkerCut : MonoBehaviour
    {
        const float RecoverySeconds = 5f;
        CardboardRunner worker;
        CharacterController controller;
        MeshFilter first, second;
        Vector3 point, normal;
        bool controllerWasEnabled;
        float recoverAt;

        internal bool Active => first;

        internal static bool TryCut(CardboardRunner worker, Vector3 contact, Vector3 blade, Material edge)
        {
            if (worker.isPlayer || !worker.isActiveAndEnabled || !worker.puppet ||
                worker.IsDetached || worker.IsTackDown || worker.Injured ||
                !worker.TryGetComponent(out CharacterController controller) || !controller.enabled)
                return false;

            var sheet = FindSheet(worker);
            if (!sheet || sheet.TryGetComponent(out MeshCollider drawing) && !drawing.enabled) return false;

            // The capsule receives the blow. Place the cut on the visible sheet at that contact.
            Vector3 localPoint = sheet.transform.InverseTransformPoint(contact);
            localPoint.z = sheet.sharedMesh.bounds.center.z;
            Vector3 worldNormal = Vector3.Cross(Vector3.up, blade);
            var localNormal = new Vector3(Vector3.Dot(worldNormal, sheet.transform.right),
                Vector3.Dot(worldNormal, sheet.transform.up), 0f);
            if (localNormal.sqrMagnitude < .01f) localNormal = Vector3.right;
            return StartCut(worker, sheet, localPoint, localNormal.normalized, edge, physical: true);
        }

        static MeshFilter FindSheet(CardboardRunner worker)
        {
            if (!worker.puppet) return null;
            foreach (var sheet in worker.puppet.GetComponentsInChildren<MeshFilter>())
                if (sheet.sharedMesh && sheet.sharedMesh.isReadable &&
                    sheet.TryGetComponent(out CardboardDrawingSurface _) &&
                    sheet.TryGetComponent(out MeshRenderer display) && display.enabled)
                    return sheet;
            return null;
        }

        static bool StartCut(CardboardRunner worker, MeshFilter sheet, Vector3 point, Vector3 normal, Material edge, bool physical)
        {
            if (!FactoryKitchenMeshCut.TrySplit(sheet.sharedMesh, point, normal, Vector3.zero, 0f,
                out var first, out var second, separateCap: true)) return false;

            var cut = worker.Cut;
            if (!cut) worker.Cut = cut = worker.gameObject.AddComponent<FactoryWorkerCut>();
            cut.worker = worker;
            cut.controller = worker.GetComponent<CharacterController>();
            cut.controllerWasEnabled = cut.controller && cut.controller.enabled;
            cut.point = point;
            cut.normal = normal;
            var materials = FactoryWorkerRepair.TearMaterials(sheet.GetComponent<MeshRenderer>().sharedMaterials, edge);
            Vector3 separation = sheet.transform.TransformDirection(normal);
            cut.first = MakePiece(sheet.transform, first, materials, separation, physical);
            cut.second = MakePiece(sheet.transform, second, materials, -separation, physical);
            if (physical)
            {
                Physics.IgnoreCollision(cut.first.GetComponent<Collider>(), cut.second.GetComponent<Collider>());
                cut.recoverAt = Time.time + RecoverySeconds;
            }
            else cut.recoverAt = float.PositiveInfinity;

            if (worker.TryGetComponent(out FactoryWorkerImpact reaction)) reaction.ResetReaction();
            if (cut.controller) cut.controller.enabled = false;
            worker.SetPuppetVisible(false);
            return true;
        }

        static MeshFilter MakePiece(Transform sheet, Mesh mesh, Material[] materials, Vector3 separation, bool physical)
        {
            var piece = new GameObject("Cut cardboard piece");
            piece.transform.SetPositionAndRotation(sheet.position + separation * .024f, sheet.rotation);
            piece.transform.localScale = sheet.lossyScale;
            var filter = piece.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = materials;
            if (physical)
            {
                var box = piece.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = Vector3.Max(mesh.bounds.size, Vector3.one * .025f);
                var body = piece.AddComponent<Rigidbody>();
                body.mass = .45f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.linearVelocity = separation + Vector3.up * .32f;
                body.angularVelocity = Vector3.Cross(separation, Vector3.up) * 2f + separation * 2.4f;
            }
            return filter;
        }

        void Update()
        {
            if (Active && Time.time >= recoverAt) Restore();
        }

        internal void Restore()
        {
            if (!Active) return;
            Remove(first);
            Remove(second);
            first = second = null;
            if (worker) worker.SetPuppetVisible(true);
            if (controller) controller.enabled = controllerWasEnabled;
        }

        static void Remove(MeshFilter piece)
        {
            if (!piece) return;
            piece.gameObject.SetActive(false);
            Destroy(piece.sharedMesh);
            Destroy(piece.gameObject);
        }

        void OnDisable() => Restore();

#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        internal FactoryCoopWorkerCut Snapshot(int index) => new FactoryCoopWorkerCut
        {
            Worker = index, Point = point, Normal = normal,
            First = FactoryCoopObjectPose.Read(first.transform), Second = FactoryCoopObjectPose.Read(second.transform)
        };

        internal static void ApplySnapshot(CardboardRunner worker, FactoryCoopWorkerCut state, FactoryKitchen kitchen)
        {
            if (worker.IsCut && (worker.Cut.point != state.Point || worker.Cut.normal != state.Normal))
                worker.Cut.Restore();
            if (!worker.IsCut)
            {
                var sheet = FindSheet(worker);
                if (!sheet || !StartCut(worker, sheet, state.Point, state.Normal, kitchen.CutEdge, physical: false)) return;
                kitchen.PlayCardboardCut(sheet.transform.TransformPoint(state.Point));
            }
            state.First.Apply(worker.Cut.first.transform);
            state.Second.Apply(worker.Cut.second.transform);
        }
#endif
    }
}
