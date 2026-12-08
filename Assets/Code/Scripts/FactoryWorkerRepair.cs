using UnityEngine;

namespace Cardboard
{
    internal sealed class FactoryWorkerRepair : MonoBehaviour
    {
        const int StaplesNeeded = 2;
        const float RepairReach = 2.45f;
        static Mesh palmMesh, drilledPalmMesh;

        FactoryStaffedGearLine line;
        CardboardRunner worker;
        FactoryInteractable control;
        MeshRenderer original;
        MeshCollider originalCollider;
        Transform upper, lower, patch;
        Mesh upperMesh, lowerMesh;
        Vector3 upperRest, lowerRest;
        Material cardboard, edge;
        bool splitBody, patched;
        int staples;
        float face, patchWidth;

        internal bool Active { get; private set; }

        internal static FactoryWorkerRepair Open(FactoryStaffedGearLine line, CardboardRunner worker, MeshFilter sheet,
            Material cardboard, Material edge, bool hand, bool roller)
        {
            var site = CardboardArt.Group("Cardboard repair site", sheet.transform, Vector3.zero);
            var repair = site.gameObject.AddComponent<FactoryWorkerRepair>();
            repair.line = line;
            repair.worker = worker;
            repair.cardboard = cardboard;
            repair.edge = edge;
            repair.Active = true;
            worker.Repair = repair;
            var bounds = sheet.sharedMesh.bounds;
            if (hand) repair.TearHand(bounds);
            else repair.TearBody(sheet, bounds, roller);
            var hit = site.gameObject.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.size = new Vector3(repair.patchWidth + .20f, .56f, 2f * repair.face + .32f);
            repair.control = site.gameObject.AddComponent<FactoryInteractable>();
            repair.control.action = FactoryAction.WorkerRepair;
            repair.UpdatePrompt();
            return repair;
        }

        void TearBody(MeshFilter sheet, Bounds bounds, bool roller)
        {
            Vector3 seam = new Vector3(bounds.center.x, Mathf.Lerp(bounds.min.y, bounds.max.y, roller ? .52f : .63f), bounds.center.z);
            Vector3 normal = new Vector3(roller ? -.22f : .52f, 1f, 0f).normalized;
            transform.localPosition = seam;
            transform.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
            patchWidth = Mathf.Clamp(bounds.size.x * .60f, .5f, .86f);
            face = bounds.extents.z + .052f;
            original = sheet.GetComponent<MeshRenderer>();
            originalCollider = sheet.GetComponent<MeshCollider>();
            if (!FactoryKitchenMeshCut.TrySplit(sheet.sharedMesh, seam, normal, Vector3.forward, float.PositiveInfinity,
                out upperMesh, out lowerMesh))
            {
                var tear = Card("Exposed corrugation", transform, new Vector3(patchWidth, .075f, bounds.size.z + .015f), edge);
                tear.localRotation = Quaternion.Euler(0f, 0f, -7f);
                return;
            }

            var materials = original.sharedMaterials;
            upper = Section("Torn upper cardboard", sheet.transform, upperMesh, materials);
            lower = Section("Torn lower cardboard", sheet.transform, lowerMesh, materials);
            upper.position += transform.up * .15f + transform.right * .05f;
            lower.position -= transform.up * .055f;
            upper.localRotation = Quaternion.Euler(0, 0, roller ? -9f : 12f);
            splitBody = true;
            original.enabled = false;
            if (originalCollider) originalCollider.enabled = false;
        }

        void TearHand(Bounds bounds)
        {
            transform.localPosition = new Vector3(bounds.center.x + bounds.extents.x * 1.02f,
                Mathf.Lerp(bounds.min.y, bounds.max.y, .46f), bounds.max.z + .13f);
            transform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            patchWidth = .32f;
            face = .044f;
            var forearm = CardboardArt.Group("Bent cardboard forearm", transform, new Vector3(0f, -.23f, 0f));
            Card("Forearm", forearm, new Vector3(.20f, .36f, .049f), cardboard);
            lower = forearm;
            lowerRest = forearm.localPosition;
            lower.localRotation = Quaternion.Euler(0f, 0f, -12f);
            upper = CreatePalm(transform, cardboard, drilled: true);
            upperRest = new Vector3(0f, .125f, 0f);
            upper.localPosition = upperRest + new Vector3(.065f, .071f, 0f);
            upper.localRotation = Quaternion.Euler(0f, 0f, 16f);
        }

        internal bool ApplyCardboard(CardboardFactoryGame game)
        {
            if (!Active || patched || !game.production || !game.production.UseRepairBlank()) return false;
            patched = true;
            patch = CardboardArt.Group("Cardboard bridge", transform, Vector3.zero);
            foreach (float side in new[] { -1f, 1f })
            {
                var plate = Card("Repair patch", patch, new Vector3(patchWidth, .34f, .043f), cardboard);
                plate.localPosition = Vector3.forward * (face * side);
                plate.localRotation = Quaternion.Euler(0f, 0f, side * 4f);
            }
            UpdatePrompt();
            game.Toast("Cardboard fitted. Fasten the patch with the stapler.", 4f);
            return true;
        }

        internal bool UseStapler(Vector3 from, Material metal)
        {
            if (!Active || (from - transform.position).sqrMagnitude > RepairReach * RepairReach) return false;
            if (!patched)
            {
                CardboardFactoryGame.Instance.Toast("Fit a thick cardboard blank over the tear first.", 3f);
                return true;
            }
            float side = transform.InverseTransformPoint(from).z < 0f ? -1f : 1f;
            var staple = Section("Repair staple", patch, FactoryStapleProjectile.StapleMesh, new[] { metal });
            staple.localPosition = new Vector3(staples == 0 ? -.025f : .025f, staples == 0 ? .108f : -.108f, (face + .047f) * side);
            staple.localRotation = Quaternion.LookRotation(Vector3.back * side);
            staple.localScale = Vector3.one * .80f;
            staples++;
            if (staples == StaplesNeeded)
            {
                if (splitBody) RestoreBody();
                else if (upper && lower)
                {
                    upper.SetLocalPositionAndRotation(upperRest, Quaternion.identity);
                    lower.SetLocalPositionAndRotation(lowerRest, Quaternion.identity);
                }
                Active = false;
                gameObject.GetComponent<Collider>().enabled = false;
                line.FinishRepair(this);
            }
            else UpdatePrompt();
            return true;
        }

        void UpdatePrompt()
        {
            control.prompt = patched ? $"LMB - STAPLE THE PATCH  {staples}/{StaplesNeeded}" :
                "E - APPLY A THICK CARDBOARD BLANK";
        }

        void RestoreBody()
        {
            if (!splitBody) return;
            splitBody = false;
            if (original) original.enabled = true;
            if (originalCollider) originalCollider.enabled = true;
            if (upper) { upper.gameObject.SetActive(false); Destroy(upper.gameObject); }
            if (lower) { lower.gameObject.SetActive(false); Destroy(lower.gameObject); }
        }

        internal void Remove()
        {
            Active = false;
            RestoreBody();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            RestoreBody();
            if (worker && worker.Repair == this) worker.Repair = null;
            if (upperMesh) Destroy(upperMesh);
            if (lowerMesh) Destroy(lowerMesh);
        }

        static Transform Section(string name, Transform parent, Mesh mesh, Material[] materials)
        {
            var section = CardboardArt.Group(name, parent, Vector3.zero);
            section.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = section.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            CardboardSurface.Configure(renderer);
            return section;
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

        internal static Transform CreatePalm(Transform parent, Material material, bool drilled)
        {
            if (!palmMesh) palmMesh = BuildPalm(false);
            if (!drilledPalmMesh) drilledPalmMesh = BuildPalm(true);
            var palm = Section(drilled ? "Punched cardboard hand" : "Cardboard hand", parent,
                drilled ? drilledPalmMesh : palmMesh, new[] { material });
            for (int i = 0; i < 4; i++)
            {
                float height = .077f + Mathf.Sin(i * Mathf.PI / 3f) * .045f;
                var finger = Card("Paper finger", palm, new Vector3(.042f, height, .042f), material);
                finger.localPosition = new Vector3(-.083f + i * .052f, .118f + height * .38f, 0f);
                finger.localRotation = Quaternion.Euler(0f, 0f, (1.5f - i) * 5f);
            }
            var thumb = Card("Paper thumb", palm, new Vector3(.055f, .11f, .042f), material);
            thumb.localPosition = new Vector3(-.134f, .048f, 0f);
            thumb.localRotation = Quaternion.Euler(0f, 0f, 34f);
            return palm;
        }

        static Mesh BuildPalm(bool drilled)
        {
            const int count = 12;
            var vertices = new Vector3[count * 4];
            var uv = new Vector2[vertices.Length];
            var triangles = new System.Collections.Generic.List<int>(count * 24);
            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 outside = Vector2.Scale(direction, new Vector2(.134f, .16f));
                Vector2 inside = drilled ? direction * .057f : Vector2.zero;
                vertices[i] = new Vector3(outside.x, outside.y, .023f);
                vertices[i + count] = new Vector3(inside.x, inside.y, .023f);
                vertices[i + count * 2] = new Vector3(outside.x, outside.y, -.023f);
                vertices[i + count * 3] = new Vector3(inside.x, inside.y, -.023f);
                int next = (i + 1) % count;
                Face(i, next, next + count, i + count);
                Face(i + count * 2, i + count * 3, next + count * 3, next + count * 2);
                Face(i, i + count * 2, next + count * 2, next);
                if (drilled) Face(i + count, next + count, next + count * 3, i + count * 3);
            }
            for (int i = 0; i < vertices.Length; i++) uv[i] = (Vector2)vertices[i] * 4f + Vector2.one * .5f;
            var mesh = new Mesh { name = drilled ? "Bore through cardboard hand" : "Cardboard palm", vertices = vertices, uv = uv,
                triangles = triangles.ToArray(), hideFlags = HideFlags.HideAndDontSave };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            void Face(int a, int b, int c, int d)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
        }
    }
}
