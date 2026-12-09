using System;
using System.Collections;
using UnityEngine;

namespace Cardboard
{
    internal sealed class FactoryWorkerRepair : MonoBehaviour
    {
        internal enum Injury { Rollers, Lathe, Drill }

        const int BothEnds = 3;
        const float RepairReach = 2.45f;
        const float PatchLength = .90f;
        const float PatchThickness = .036f;
        static readonly Vector2 DrillOpeningRadius = new Vector2(.135f, .155f);

        CardboardRunner worker;
        FactoryStaffedGearLine line;
        BoxCollider repairTarget;
        MeshFilter sheet;
        FactoryWorkerAppearance appearance;
        MeshCollider drawingCollider;
        Mesh intactMesh, tornMesh;
        Material[] intactMaterials;
        Transform standingParent, patch, strip;
        readonly Transform[] guides = new Transform[2];
        readonly Vector2[] ends = new Vector2[2];
        Vector3 standingPosition;
        Quaternion standingRotation;
        Vector3 landingPosition;
        float fallAge, restingHeight;
        Rigidbody fallenBody;
        Material cardboard, edge;
        Vector3[] intactVertices, tornVertices;
        int[] intactTriangles, tornTriangles;
        int tornFaceCount;
        bool patched;
        int fastened;
        float face, patchSide;

        internal bool Active { get; private set; }
        internal bool Fastened => fastened == BothEnds;

        internal static Vector3 TearCenter(Bounds bounds, Injury injury)
        {
            float height = injury == Injury.Drill ? .85f : injury == Injury.Rollers ? .52f : .63f;
            float x = bounds.center.x + TearSide(injury) * bounds.extents.x * .38f;
            return new Vector3(x, Mathf.Lerp(bounds.min.y, bounds.max.y, height), bounds.center.z);
        }

        static float TearSide(Injury injury) => injury == Injury.Drill ? 0f : injury == Injury.Rollers ? 1f : -1f;

        internal static FactoryWorkerRepair Open(FactoryStaffedGearLine line, CardboardRunner worker, MeshFilter sheet,
            Material cardboard, Material edge, Injury injury, Vector3 landing, Vector3 kick, Vector3 spin, Mesh preparedTear)
        {
            var site = CardboardArt.Group("Cardboard repair site", sheet.transform, Vector3.zero);
            var repair = site.gameObject.AddComponent<FactoryWorkerRepair>();
            repair.line = line;
            repair.worker = worker;
            repair.cardboard = cardboard;
            repair.edge = edge;
            repair.Active = true;
            worker.Repair = repair;
            repair.OpenTear(sheet, edge, injury, preparedTear);

            var hit = repair.repairTarget = site.gameObject.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.size = new Vector3(1.12f, .98f, 2f * repair.face + .38f);
            site.gameObject.AddComponent<FactoryInteractable>().action = FactoryAction.WorkerRepair;
            repair.Fall(landing, kick, spin);
            return repair;
        }

        internal static Mesh CreateTear(Mesh intact, Injury injury)
        {
            Vector2 center = TearCenter(intact.bounds, injury);
            return injury == Injury.Drill
                ? FactoryKitchenMeshCut.TearOpening(intact, center, DrillOpeningRadius)
                : FactoryKitchenMeshCut.TearFromEdge(intact, center, TearSide(injury), injury == Injury.Rollers ? .12f : -.17f);
        }

        internal static Material[] TearMaterials(Material[] intact, Material edge)
        {
            var materials = new Material[intact.Length + 1];
            intact.CopyTo(materials, 0);
            materials[materials.Length - 1] = edge;
            return materials;
        }

        void OpenTear(MeshFilter model, Material edge, Injury injury, Mesh preparedTear)
        {
            sheet = model;
            appearance = sheet.GetComponent<FactoryWorkerAppearance>();
            if (appearance) appearance.FreezeExpression = true;
            intactMesh = sheet.sharedMesh;
            Bounds bounds = intactMesh.bounds;
            transform.localPosition = TearCenter(bounds, injury);
            face = bounds.extents.z + .035f;
            tornMesh = preparedTear ? preparedTear : CreateTear(intactMesh, injury);
            intactVertices = intactMesh.vertices;
            intactTriangles = intactMesh.triangles;
            tornVertices = tornMesh.vertices;
            tornTriangles = tornMesh.triangles;
            tornFaceCount = tornTriangles.Length - (int)tornMesh.GetIndexCount(tornMesh.subMeshCount - 1);
            var renderer = sheet.GetComponent<MeshRenderer>();
            intactMaterials = renderer.sharedMaterials;
            renderer.sharedMaterials = TearMaterials(intactMaterials, edge);
            sheet.sharedMesh = tornMesh;
            drawingCollider = sheet.GetComponent<MeshCollider>();
            if (drawingCollider) drawingCollider.enabled = false;
        }

        void Fall(Vector3 landing, Vector3 kick, Vector3 spin)
        {
            standingParent = worker.puppet.parent;
            standingPosition = worker.transform.position;
            standingRotation = worker.transform.rotation;
            landingPosition = landing;
            worker.PlaceAtWorkAnchor(standingPosition, false);

            var body = new GameObject("Fallen cardboard worker", typeof(BoxCollider), typeof(Rigidbody));
            body.transform.SetParent(line.transform, false);
            var bounds = tornMesh.bounds;
            body.transform.SetPositionAndRotation(sheet.transform.TransformPoint(bounds.center), sheet.transform.rotation);
            var box = body.GetComponent<BoxCollider>();
            box.size = Vector3.Max(new Vector3(.1f, .1f, .065f), Vector3.Scale(bounds.size, sheet.transform.lossyScale));
            restingHeight = box.size.z * .5f + .012f;
            worker.puppet.SetParent(body.transform, true);

            fallenBody = body.GetComponent<Rigidbody>();
            fallenBody.mass = 1.15f;
            fallenBody.linearDamping = .28f;
            fallenBody.angularDamping = .44f;
            fallenBody.interpolation = RigidbodyInterpolation.Interpolate;
            fallenBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            fallenBody.linearVelocity = kick;
            fallenBody.angularVelocity = spin;
        }

        void FixedUpdate()
        {
            if (!fallenBody) return;
            fallAge += Time.fixedDeltaTime;
            var offset = line.transform.InverseTransformVector(fallenBody.position - landingPosition);
            bool offDeck = offset.y < -.08f;
            bool leftAisle = fallAge > .32f && (Mathf.Abs(offset.x) > 1f || Mathf.Abs(offset.z) > 1.65f);
            bool caughtAboveFloor = fallAge > 1.65f && offset.y > restingHeight + .24f;
            if (!offDeck && !leftAisle && !caughtAboveFloor) return;

            // Return a displaced worker to the clear aisle beside their own machine.
            fallenBody.linearVelocity = fallenBody.angularVelocity = Vector3.zero;
            fallenBody.interpolation = RigidbodyInterpolation.None;
            Vector3 position = landingPosition + line.transform.up * restingHeight;
            Quaternion rotation = Quaternion.LookRotation(line.transform.up, line.transform.forward);
            fallenBody.position = position;
            fallenBody.rotation = rotation;
            fallenBody.transform.SetPositionAndRotation(position, rotation);
            fallenBody.Sleep();
        }

        internal string Prompt(CardboardFactoryGame game)
        {
            if (patched) return fastened == 0 ? "LMB - STAPLE BOTH ENDS  0/2" : "LMB - STAPLE THE OTHER END  1/2";
            return game.production && game.production.HasRepairBlank ? "HOLD LMB AND DRAG ACROSS THE TEAR" :
                "BRING A THICK CARDBOARD BLANK";
        }

        internal bool BeginPatch(Ray aim)
        {
            if (!Active || patched || patch) return false;
            patchSide = transform.InverseTransformPoint(aim.origin).z < 0f ? -1f : 1f;
            if (!TryAim(aim, face, out ends[0]) || !PaperAt(ends[0], tornVertices, tornTriangles, tornFaceCount)) return false;
            patch = CardboardArt.Group("Cardboard bridge", transform, Vector3.zero);
            strip = Card("Repair patch", patch, Vector3.one, cardboard);
            PositionStrip(ends[0]);
            return true;
        }

        internal void DragPatch(Ray aim)
        {
            if (TryAim(aim, face, out var end))
                PositionStrip(ends[0] + Vector2.ClampMagnitude(end - ends[0], PatchLength));
        }

        internal void FinishPatch(CardboardFactoryGame game, Ray aim)
        {
            var target = game.TargetForRay(aim);
            if (!target || target.gameObject != gameObject || !TryAim(aim, face, out ends[1]) ||
                !BridgesTear() || !game.production.UseRepairBlank())
            {
                CancelPatch();
                game.Toast("Release the cardboard on the far side of the tear.", 3f);
                return;
            }

            patched = true;
            PositionStrip(ends[1]);
            for (int i = 0; i < ends.Length; i++)
            {
                var mark = Card("Staple guide", patch, new Vector3(.057f, .030f, .010f), edge);
                mark.localPosition = OnPatch(ends[i]);
                mark.localRotation = strip.localRotation;
                guides[i] = mark;
            }
            game.Toast("Cardboard fitted. Staple each end to the worker.", 4f);
        }

        internal void CancelPatch()
        {
            if (!patch || patched) return;
            patch.gameObject.SetActive(false);
            Destroy(patch.gameObject);
            patch = strip = null;
        }

        bool BridgesTear()
        {
            float length = Vector2.Distance(ends[0], ends[1]);
            if (length < .16f || length > PatchLength || !PaperAt(ends[1], tornVertices, tornTriangles, tornFaceCount))
                return false;
            int samples = Mathf.CeilToInt(length / .018f);
            for (int i = 1; i < samples; i++)
            {
                Vector2 point = Vector2.Lerp(ends[0], ends[1], i / (float)samples);
                if (!PaperAt(point, tornVertices, tornTriangles, tornFaceCount) &&
                    PaperAt(point, intactVertices, intactTriangles, intactTriangles.Length))
                    return true;
            }
            return false;
        }

        bool PaperAt(Vector2 point, Vector3[] vertices, int[] triangles, int count)
        {
            point += (Vector2)transform.localPosition;
            for (int i = 0; i < count; i += 3)
            {
                Vector2 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                float area = Turn(a, b, c);
                if (Mathf.Abs(area) < 1e-8f) continue;
                if (Turn(a, b, point) / area >= -.0001f && Turn(b, c, point) / area >= -.0001f &&
                    Turn(c, a, point) / area >= -.0001f) return true;
            }
            return false;
        }

        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        bool TryAim(Ray aim, float depth, out Vector2 point)
        {
            point = default;
            Vector3 origin = transform.InverseTransformPoint(aim.origin);
            Vector3 direction = transform.InverseTransformVector(aim.direction);
            if (Mathf.Abs(direction.z) < .001f || origin.z * patchSide <= depth) return false;
            float distance = (patchSide * depth - origin.z) / direction.z;
            if (distance < 0f || distance > RepairReach) return false;
            point = origin + direction * distance;
            return true;
        }

        void PositionStrip(Vector2 end)
        {
            Vector2 span = end - ends[0];
            Vector2 middle = (ends[0] + end) * .5f;
            strip.localPosition = new Vector3(middle.x, middle.y, face * patchSide);
            strip.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);
            strip.localScale = new Vector3(span.magnitude + .115f, .17f, PatchThickness);
        }

        Vector3 OnPatch(Vector2 point) => new Vector3(point.x, point.y, patchSide * (face + PatchThickness * .5f));

        internal bool UseStapler(Ray aim, Material metal)
        {
            if (!Active || Fastened) return false;
            var game = CardboardFactoryGame.Instance;
            if (!patched)
            {
                game.Toast("Fit a cardboard strip across the tear first.", 3f);
                return true;
            }
            if (!TryAim(aim, face + PatchThickness * .5f, out var point)) return false;
            float first = (point - ends[0]).sqrMagnitude, second = (point - ends[1]).sqrMagnitude;
            int end = first < second ? 0 : 1;
            if (Mathf.Min(first, second) > .115f * .115f || (fastened & (1 << end)) != 0)
            {
                game.Toast("Aim at an unfastened end of the strip.", 2f);
                return true;
            }

            var staple = CardboardArt.Group("Repair staple", patch, OnPatch(ends[end]) + Vector3.forward * (patchSide * .005f));
            staple.gameObject.AddComponent<MeshFilter>().sharedMesh = FactoryStapleProjectile.StapleMesh;
            staple.gameObject.AddComponent<MeshRenderer>().sharedMaterial = metal;
            staple.localRotation = strip.localRotation * Quaternion.LookRotation(Vector3.back * patchSide);
            staple.localScale = Vector3.one * .80f;
            guides[end].gameObject.SetActive(false);
            fastened |= 1 << end;
            if (Fastened) repairTarget.enabled = false;
            return true;
        }

        internal IEnumerator StandUp(Func<bool> canStand)
        {
            var puppet = worker.puppet;
            Vector3 center = sheet.transform.TransformPoint(intactMesh.bounds.center);
            Vector3 pivot = puppet.InverseTransformPoint(center);
            Vector3 feet = center - line.transform.up * Vector3.Dot(center - landingPosition, line.transform.up);

            puppet.SetParent(standingParent, true);
            Vector3 startPosition = puppet.position, startScale = puppet.localScale;
            Quaternion startRotation = puppet.rotation;
            worker.PlaceAtWorkAnchor(feet, false);
            worker.transform.rotation = standingRotation;
            puppet.SetPositionAndRotation(startPosition, startRotation);
            ReleaseBody();
            RestoreSheet();

            Vector3 uprightCenter = worker.transform.TransformPoint(pivot);
            float elapsed = 0f;
            const float duration = .88f;
            while (elapsed < duration)
            {
                if (canStand())
                {
                    elapsed += Mathf.Min(.05f, Time.deltaTime);
                    float blend = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                    puppet.rotation = Quaternion.Slerp(startRotation, standingRotation, blend);
                    puppet.localScale = Vector3.Lerp(startScale, Vector3.one, blend);
                    puppet.position += Vector3.Lerp(center, uprightCenter, blend) - puppet.TransformPoint(pivot);
                    var toWorld = sheet.transform.localToWorldMatrix;
                    float bottom = float.PositiveInfinity;
                    foreach (Vector3 vertex in intactVertices)
                        bottom = Mathf.Min(bottom, toWorld.MultiplyPoint3x4(vertex).y);
                    puppet.position += Vector3.up * (Mathf.Max(0f, feet.y - bottom) * Mathf.Clamp01(blend * 5f));
                }
                yield return null;
            }

            puppet.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            puppet.localScale = Vector3.one;
            worker.PlaceAtWorkAnchor(feet, true);
            Active = false;
        }

        void RestoreWorker()
        {
            if (worker && worker.puppet && standingParent)
            {
                worker.puppet.SetParent(standingParent, false);
                worker.puppet.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                worker.puppet.localScale = Vector3.one;
                worker.transform.rotation = standingRotation;
                worker.PlaceAtWorkAnchor(standingPosition, true);
            }
            RestoreSheet();
            ReleaseBody();
        }

        void RestoreSheet()
        {
            if (!sheet) return;
            sheet.sharedMesh = intactMesh;
            sheet.GetComponent<MeshRenderer>().sharedMaterials = intactMaterials;
            if (drawingCollider) drawingCollider.enabled = true;
            if (appearance) appearance.FreezeExpression = false;
        }

        void ReleaseBody()
        {
            if (!fallenBody) return;
            fallenBody.gameObject.SetActive(false);
            Destroy(fallenBody.gameObject);
            fallenBody = null;
        }

        internal void Remove()
        {
            if (Active) RestoreWorker();
            Active = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (Active) RestoreWorker();
            if (worker && worker.Repair == this) worker.Repair = null;
            if (tornMesh) Destroy(tornMesh);
        }

        static Transform Card(string name, Transform parent, Vector3 size, Material material)
        {
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = name;
            panel.transform.SetParent(parent, false);
            panel.transform.localScale = size;
            panel.GetComponent<Collider>().enabled = false;
            panel.GetComponent<MeshRenderer>().sharedMaterial = material;
            return panel.transform;
        }
    }
}
