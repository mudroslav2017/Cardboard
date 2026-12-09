using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cardboard
{
    internal sealed class FactoryPaperFold
    {
        const float Duration = 1.65f;
        const float UnfoldDuration = 1.58f;
        static readonly Vector3 FoldAngles = new(144f, -155f, 148f);
        readonly FactoryPaperActions owner;
        readonly CardboardFactoryGame game;
        readonly CardboardRunner worker;
        readonly Mesh flat;
        readonly CardboardDrawingSurface drawing;
        readonly CharacterController capsule;
        readonly List<Collider> disabledShapes = new();
        readonly RaycastHit[] supports = new RaycastHit[16];
        readonly Collider[] blockers = new Collider[16];
        readonly Pose home, start;
        readonly Transform sourceModel;
        readonly Vector3 modelScale, modelCenter;
        readonly Vector3 endCenter;
        readonly Quaternion endRotation;
        readonly Transform sheet;
        readonly FactoryCardboardBend bend;
        readonly FactoryPaperDart dart;
        readonly Material[] sheetMaterials;
        FactoryPhysicsProp prop;
        Vector3 contactPoint, standingCenter;
        Quaternion contactRotation, standingRotation;
        float contactBottom, standingBottom;
        float elapsed, unfold;
        bool built, landed, outOfWorld;

        internal static FactoryPaperFold Begin(FactoryPaperActions owner, CardboardFactoryGame game, CardboardRunner worker)
        {
            foreach (var source in worker.puppet.GetComponentsInChildren<MeshFilter>())
                if (source.sharedMesh && source.sharedMesh.isReadable &&
                    source.TryGetComponent(out CardboardDrawingSurface drawing) &&
                    source.TryGetComponent(out MeshRenderer display) && display.enabled)
                    return new FactoryPaperFold(owner, game, worker, source, drawing, display);
            return null;
        }

        FactoryPaperFold(FactoryPaperActions owner, CardboardFactoryGame game, CardboardRunner worker,
            MeshFilter source, CardboardDrawingSurface drawing, MeshRenderer display)
        {
            this.owner = owner;
            this.game = game;
            this.worker = worker;
            this.drawing = drawing;
            sourceModel = source.transform;
            flat = source.sharedMesh;
            capsule = worker.GetComponent<CharacterController>();
            home = new Pose(worker.transform.position, worker.transform.rotation);
            modelScale = source.transform.lossyScale;
            modelCenter = flat.bounds.center;
            start = new Pose(source.transform.position, source.transform.rotation);

            var lens = game.ActionLens;
            endCenter = lens.TransformPoint(new Vector3(0, -.30f, 1.35f));
            var horizontal = Vector3.ProjectOnPlane(lens.forward, Vector3.up);
            endRotation = Quaternion.LookRotation(horizontal, Vector3.up);

            sheetMaterials = display.sharedMaterials;
            for (int i = 0; i < sheetMaterials.Length; i++)
                if (sheetMaterials[i]) sheetMaterials[i] = new Material(sheetMaterials[i]);
            sheet = NewModel("Worker sheet being folded", game.transform, flat, sheetMaterials);
            bend = new FactoryCardboardBend(sheet.GetComponent<MeshFilter>(), subdivideSheet: true);
            dart = new FactoryPaperDart(flat, bend);
            worker.IsFolded = true;
            foreach (var shape in worker.GetComponentsInChildren<Collider>())
            {
                if (!shape.enabled) continue;
                disabledShapes.Add(shape);
                shape.enabled = false;
            }
            worker.SetPuppetVisible(false);
            PoseFold(0f);
        }

        static Transform NewModel(string name, Transform parent, Mesh mesh, Material[] materials)
        {
            var node = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            return node.transform;
        }

        internal bool TickFold(float dt)
        {
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / Duration);
            PoseFold(t);
            if (t < 1f) return false;
            built = true;
            sheet.name = "Paper airplane";
            var bounds = bend.Mesh.bounds;
            var box = sheet.gameObject.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            sheet.gameObject.AddComponent<Rigidbody>().mass = .19f;
            prop = sheet.gameObject.AddComponent<FactoryPhysicsProp>();
            prop.itemName = "paper airplane";
            sheet.gameObject.AddComponent<FactoryPaperPlane>().Fold = this;
            var target = sheet.gameObject.AddComponent<FactoryInteractable>();
            target.action = FactoryAction.PhysicsProp;
            target.prompt = "E - PICK UP PAPER PLANE";
            return true;
        }

        void PoseFold(float t)
        {
            float reach = Ease(t, 0f, .37f);
            var center = Vector3.Lerp(start.position + start.rotation * Vector3.Scale(modelCenter, modelScale),
                endCenter, reach);
            PoseSheet(t, center, start.rotation, endRotation * Quaternion.Euler(0, 0, -8));
        }

        void PoseSheet(float t, Vector3 center, Quaternion standing, Quaternion flying)
        {
            float flip = Ease(t, .12f, .49f);
            float blend = Ease(t, .43f, .80f);
            float spread = Ease(t, .70f, .98f);
            var paperRotation = Quaternion.Slerp(standing, flying * Quaternion.Euler(74, 0, 0), flip);
            var rotation = Quaternion.Slerp(paperRotation, flying, blend);
            var scale = modelScale * Mathf.Lerp(1f, .72f, Ease(t, .29f, .62f));
            bend.Bend(FoldAngles.x * Ease(t, .15f, .42f), FoldAngles.y * Ease(t, .29f, .56f),
                FoldAngles.z * Ease(t, .43f, .68f), updateMesh: false);
            dart.Pose(bend.BendPoint(modelCenter), scale, Quaternion.Inverse(rotation) * paperRotation, blend, spread);
            sheet.SetPositionAndRotation(center, rotation);
        }

        internal void RecoverFromFall() => outOfWorld = true;

        internal bool TryLand(Vector3 point)
        {
            if (!built || landed) return false;
            Vector3 forward = Vector3.ProjectOnPlane(sheet.forward, Vector3.up);
            Quaternion heading = forward.sqrMagnitude > .01f ? Quaternion.LookRotation(forward) : home.rotation;
            if (!FindStandingSpot(point, heading, out var feet)) return false;
            landed = true;
            contactPoint = sheet.position;
            contactRotation = sheet.rotation;
            contactBottom = contactPoint.y + dart.LowestPoint(contactRotation);
            sheet.GetComponent<Collider>().enabled = false;
            sheet.GetComponent<FactoryInteractable>().enabled = false;
            var body = prop.Body;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.position = contactPoint;
            body.rotation = contactRotation;

            // Set the hidden worker first, then animate to its exact visible resting pose.
            worker.transform.SetPositionAndRotation(feet, heading);
            worker.PreparePaperLanding();
            standingRotation = sourceModel.rotation;
            standingCenter = sourceModel.TransformPoint(modelCenter);
            standingBottom = float.PositiveInfinity;
            foreach (var vertex in bend.FlatPositions)
                standingBottom = Mathf.Min(standingBottom, sourceModel.TransformPoint(vertex).y);
            return true;
        }

        internal bool TickUnfold(float dt)
        {
            if (!built) return false;
            if (!worker || !sheet || outOfWorld)
            {
                Cancel();
                return true;
            }
            if (!landed) return false;
            unfold += dt;
            float t = Mathf.Clamp01(unfold / UnfoldDuration);
            var center = Vector3.Lerp(contactPoint, standingCenter, Ease(t, .10f, .82f));
            PoseSheet(1f - t, center, standingRotation, contactRotation);
            float bottom = Mathf.Lerp(contactBottom, standingBottom, Ease(t, 0f, .65f));
            sheet.position += Vector3.up * (bottom - sheet.position.y - dart.LowestPoint(sheet.rotation));
            if (t < 1f) return false;
            owner.MarkFold(drawing, flat);
            worker.FinishPaperLanding();
            ShowWorker();
            Dispose();
            return true;
        }

        bool FindStandingSpot(Vector3 point, Quaternion rotation, out Vector3 feet)
        {
            feet = default;
            var center = new Vector3(sheet.position.x, point.y, sheet.position.z);
            if (!capsule)
            {
                feet = center;
                return true;
            }
            if (StandingSpot(center, rotation, out feet) || StandingSpot(point, rotation, out feet)) return true;
            // The plane's nose or wing can catch an edge. Look for room immediately beside the contact.
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI * .25f;
                float radius = i < 8 ? .35f : .72f;
                var spot = point + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (StandingSpot(spot, rotation, out feet)) return true;
            }
            return false;
        }

        bool StandingSpot(Vector3 point, Quaternion rotation, out Vector3 feet)
        {
            feet = point;
            const int mask = ~((1 << 9) | (1 << CardboardMarkerHand.HandLayer));
            int count = Physics.RaycastNonAlloc(point + Vector3.up * .14f, Vector3.down, supports, .42f, mask, QueryTriggerInteraction.Ignore);
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
                if (!supports[i].collider.transform.IsChildOf(sheet) && (!hit.collider || supports[i].distance < hit.distance))
                    hit = supports[i];
            if (!hit.collider || hit.normal.y < .62f ||
                (hit.rigidbody && !hit.rigidbody.isKinematic && !hit.rigidbody.IsSleeping())) return false;
            Vector3 scale = worker.transform.lossyScale;
            float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float height = Mathf.Max(radius * 2f, capsule.height * Mathf.Abs(scale.y));
            Vector3 offset = rotation * Vector3.Scale(capsule.center, scale);
            var bottom = hit.point + Vector3.ProjectOnPlane(offset, Vector3.up) + Vector3.up * (radius + .015f);
            var top = bottom + Vector3.up * (height - radius * 2f);
            count = Physics.OverlapCapsuleNonAlloc(bottom, top, Mathf.Max(.01f, radius - capsule.skinWidth), blockers,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!blockers[i].transform.IsChildOf(sheet)) return false;
            feet = hit.point + Vector3.up * (height * .5f - offset.y + .015f);
            return true;
        }

        static float Ease(float t, float start, float end) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        internal void Cancel()
        {
            if (worker) worker.transform.SetPositionAndRotation(home.position, home.rotation);
            ShowWorker();
            Dispose();
        }

        void ShowWorker()
        {
            if (!worker) return;
            worker.IsFolded = false;
            worker.SetPuppetVisible(true);
            foreach (var shape in disabledShapes)
                if (shape) shape.enabled = true;
        }

        void Dispose()
        {
            built = false;
            if (prop && game.objectCarry && game.objectCarry.Held == prop) game.objectCarry.Release(false);
            if (sheet) { sheet.gameObject.SetActive(false); Object.Destroy(sheet.gameObject); }
            Object.Destroy(bend.Mesh);
            foreach (var material in sheetMaterials) Object.Destroy(material);
        }
    }
}
