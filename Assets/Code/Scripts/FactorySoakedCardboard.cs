using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    [DisallowMultipleComponent, RequireComponent(typeof(CardboardRunner), typeof(CharacterController))]
    public sealed class FactorySoakedCardboard : MonoBehaviour
    {
        static readonly int WetSpot = Shader.PropertyToID("_CardboardWetSpot");
        static readonly int WetAmount = Shader.PropertyToID("_CardboardWetAmount");
        const float FirstHinge = .39f;
        const float SecondHinge = .69f;
        const float FoldHeight = .69f;
        [SerializeField] bool stationWorker;
        [SerializeField] Shader soakedShader;
        Vector3 homePosition;
        Quaternion homeRotation;
        internal bool StationWorker => stationWorker;

        sealed class Skin
        {
            public MeshRenderer source;
            public SkinnedMeshRenderer renderer;
            public Mesh mesh;
            public Material[] baseMaterials, soakedMaterials;
            public bool wasEnabled;
        }

        readonly List<Skin> skins = new List<Skin>();
        readonly List<Material> currentMaterials = new List<Material>();
        CardboardRunner runner;
        CharacterController controller;
        Transform rig, lowerHinge, upperHinge, stainBone;
        Vector3 stainCenter, restCenter, windVelocity;
        float restHeight, wetness, spread, fold, wetFallSpeed;
        float foldDirection;

        internal bool IsWet => rig;
        internal float Fold => fold;

        void Awake()
        {
            runner = GetComponent<CardboardRunner>();
            controller = GetComponent<CharacterController>();
            homePosition = transform.position;
            homeRotation = transform.rotation;
        }

        internal void Soak(Vector3 impact, Vector3 incoming, float amount)
        {
            if (!runner.puppet || !controller.enabled || runner.IsTackDown || amount <= 0f) return;
            if (!IsWet)
            {
                BuildRig();
                restHeight = controller.height;
                restCenter = controller.center;
                Vector3 local = runner.puppet.InverseTransformPoint(impact);
                stainBone = local.y >= SecondHinge ? upperHinge : local.y >= FirstHinge ? lowerHinge : rig;
                stainCenter = stainBone.InverseTransformPoint(impact);
                foldDirection = Vector3.Dot(incoming, runner.puppet.forward) < 0f ? 1f : -1f;
                spread = .09f;
            }
            wetness = Mathf.Clamp01(wetness + amount);
        }

        internal void Dry(float amount)
        {
            wetness = Mathf.Max(0f, wetness - amount);
        }

        internal void Push(Vector3 direction, float intensity, float dt)
        {
            if (!controller.enabled || runner.IsTackDown) return;
            direction.y = Mathf.Clamp(direction.y, -.28f, .32f);
            windVelocity = Vector3.ClampMagnitude(windVelocity + direction * (intensity * 15f * dt), 4.5f);
        }

        internal void ApplyWetGravity(float dt)
        {
            if (!controller.enabled) return;
            wetFallSpeed = Mathf.Max(-9f, wetFallSpeed - 17f * dt);
            if ((controller.Move(Vector3.up * wetFallSpeed * dt) & CollisionFlags.Below) != 0) wetFallSpeed = -1f;
        }

        void LateUpdate()
        {
            var game = CardboardFactoryGame.Instance;
            if (!game || game.MultiplayerPrototype || game.MenuActive || game.FilmActive || game.CaptureActive || game.Ended) return;
            TickWetState(Time.deltaTime);
        }

        internal void TickWetState(float dt)
        {
            if (controller.enabled && !runner.IsTackDown && windVelocity.sqrMagnitude > .0001f)
            {
                controller.Move(windVelocity * dt);
                windVelocity *= Mathf.Exp(-4f * dt);
            }
            if (!IsWet) return;

            float target = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .78f, wetness));
            fold = Mathf.MoveTowards(fold, target, dt * (wetness > 0f ? 2.2f : 1.65f));
            spread = Mathf.MoveTowards(spread, 2.1f, dt * 1.55f);
            if (wetness <= 0f && fold <= 0f)
            {
                Clear();
                return;
            }

            // Both joints bend only across the width of the sheet.
            float flutter = Vector3.Dot(windVelocity, runner.puppet.forward) * Mathf.Sin(Time.time * 17f) * 2.2f * fold;
            float bend = foldDirection * fold;
            lowerHinge.localRotation = Quaternion.Euler(77f * bend + flutter, 0f, 0f);
            upperHinge.localRotation = Quaternion.Euler(74f * bend - flutter, 0f, 0f);
            float height = Mathf.Lerp(restHeight, Mathf.Max(controller.radius * 2f, FoldHeight), fold);
            controller.height = height;
            controller.center = restCenter + Vector3.up * ((height - restHeight) * .5f);

            var position = stainBone.TransformPoint(stainCenter);
            var spot = new Vector4(position.x, position.y, position.z, spread);
            foreach (var skin in skins)
            {
                skin.source.GetSharedMaterials(currentMaterials);
                bool changed = false;
                for (int i = 0; i < skin.baseMaterials.Length && i < currentMaterials.Count; i++)
                {
                    if (skin.baseMaterials[i] == currentMaterials[i]) continue;
                    if (skin.soakedMaterials[i]) Destroy(skin.soakedMaterials[i]);
                    skin.baseMaterials[i] = currentMaterials[i];
                    skin.soakedMaterials[i] = SoakedMaterial(currentMaterials[i]);
                    changed = true;
                }
                if (changed) skin.renderer.sharedMaterials = skin.soakedMaterials;
                skin.renderer.GetPropertyBlock(properties);
                properties.SetVector(WetSpot, spot);
                properties.SetFloat(WetAmount, Mathf.Clamp01(wetness * 1.45f));
                skin.renderer.SetPropertyBlock(properties);
            }
        }

        MaterialPropertyBlock properties;

        void BuildRig()
        {
            var puppet = runner.puppet;
            var sources = puppet.GetComponentsInChildren<MeshRenderer>(true);
            properties ??= new MaterialPropertyBlock();
            rig = CardboardArt.Group("Soaked cardboard fold rig", puppet, Vector3.zero);
            lowerHinge = CardboardArt.Group("Lower fold across sheet", rig, Vector3.up * FirstHinge);
            upperHinge = CardboardArt.Group("Upper fold across sheet", lowerHinge, Vector3.up * (SecondHinge - FirstHinge));
            var bones = new[] { rig, lowerHinge, upperHinge };

            foreach (var source in sources)
            {
                if (!source.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable)
                    continue;
                var mesh = Instantiate(filter.sharedMesh);
                mesh.name = filter.sharedMesh.name + " folded";
                var weights = new BoneWeight[mesh.vertexCount];
                var vertices = mesh.vertices;
                Matrix4x4 toPuppet = puppet.worldToLocalMatrix * source.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float y = toPuppet.MultiplyPoint3x4(vertices[i]).y;
                    int bone = y < (FirstHinge + SecondHinge) * .5f ? 0 : 1;
                    float hinge = bone == 0 ? FirstHinge : SecondHinge;
                    float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hinge - .10f, hinge + .10f, y));
                    weights[i] = new BoneWeight { boneIndex0 = bone, boneIndex1 = bone + 1, weight0 = 1f - blend, weight1 = blend };
                }
                mesh.boneWeights = weights;
                var bind = new Matrix4x4[bones.Length];
                for (int i = 0; i < bind.Length; i++)
                    bind[i] = bones[i].worldToLocalMatrix * source.transform.localToWorldMatrix;
                mesh.bindposes = bind;

                var node = CardboardArt.Group("Folding sheet", source.transform, Vector3.zero);
                node.gameObject.layer = source.gameObject.layer;
                var display = node.gameObject.AddComponent<SkinnedMeshRenderer>();
                display.sharedMesh = mesh;
                display.bones = bones;
                display.rootBone = rig;
                display.updateWhenOffscreen = true;
                display.shadowCastingMode = source.shadowCastingMode;
                display.receiveShadows = source.receiveShadows;
                var materials = source.sharedMaterials;
                var stained = new Material[materials.Length];
                for (int i = 0; i < stained.Length; i++) stained[i] = SoakedMaterial(materials[i]);
                display.sharedMaterials = stained;
                source.GetPropertyBlock(properties);
                display.SetPropertyBlock(properties);
                skins.Add(new Skin { source = source, renderer = display, mesh = mesh, baseMaterials = materials,
                    soakedMaterials = stained, wasEnabled = source.enabled });
                display.enabled = source.enabled;
                source.enabled = false;
            }
        }

        Material SoakedMaterial(Material source)
        {
            if (!source) return null;
            var material = new Material(source);
            if (soakedShader) material.shader = soakedShader;
            if (source.IsKeywordEnabled(CardboardDrawingSurface.GearDamageKeyword))
            {
                material.SetTexture(CardboardDrawingSurface.GearHoleMask, source.GetTexture(CardboardDrawingSurface.GearHoleMask));
                material.EnableKeyword(CardboardDrawingSurface.GearDamageKeyword);
            }
            if (source.IsKeywordEnabled(CardboardDrawingSurface.FoldCreaseKeyword))
            {
                material.SetTexture(CardboardDrawingSurface.FoldCreaseMask, source.GetTexture(CardboardDrawingSurface.FoldCreaseMask));
                material.EnableKeyword(CardboardDrawingSurface.FoldCreaseKeyword);
            }
            return material;
        }

        internal void PoseAttachment(Transform staple, Vector3 position, Quaternion rotation)
        {
            bool upper = position.y >= (FirstHinge + SecondHinge) * .5f;
            float hinge = upper ? SecondHinge : FirstHinge;
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hinge - .10f, hinge + .10f, position.y));
            Transform first = upper ? lowerHinge : rig;
            Transform second = upper ? upperHinge : lowerHinge;
            Vector3 a = first.TransformPoint(position - Vector3.up * (upper ? FirstHinge : 0f));
            Vector3 b = second.TransformPoint(position - Vector3.up * hinge);
            staple.SetPositionAndRotation(Vector3.Lerp(a, b, blend),
                Quaternion.Slerp(first.rotation, second.rotation, blend) * rotation);
        }

        internal void Clear()
        {
            if (rig && controller)
            {
                controller.height = restHeight;
                controller.center = restCenter;
            }
            foreach (var skin in skins)
            {
                if (skin.source) skin.source.enabled = skin.wasEnabled;
                if (skin.renderer)
                {
                    skin.renderer.gameObject.SetActive(false);
                    Destroy(skin.renderer.gameObject);
                }
                if (skin.mesh) Destroy(skin.mesh);
                foreach (var material in skin.soakedMaterials)
                    if (material) Destroy(material);
            }
            skins.Clear();
            if (rig)
            {
                rig.gameObject.SetActive(false);
                Destroy(rig.gameObject);
            }
            rig = null;
            wetness = fold = wetFallSpeed = 0f;
            windVelocity = Vector3.zero;
        }

        internal void ResetShift()
        {
            Clear();
            if (!stationWorker || !controller.enabled) return;
            controller.enabled = false;
            transform.SetPositionAndRotation(homePosition, homeRotation);
            controller.enabled = true;
        }

        void OnDisable()
        {
            if (Application.isPlaying) Clear();
        }
    }
}
