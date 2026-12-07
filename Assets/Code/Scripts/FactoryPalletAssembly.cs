using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    [RequireComponent(typeof(FactoryCraneLoad))]
    public sealed class FactoryPalletAssembly : MonoBehaviour
    {
        const int Capacity = 10;
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] FactoryInteractable pickup;
        [SerializeField] BoxCollider intake;
        [SerializeField] TextMesh counter;
        [SerializeField] MeshRenderer[] outline = System.Array.Empty<MeshRenderer>();
        [SerializeField] Material packedGearMaterial;

        readonly List<FactoryPhysicsProp> gears = new List<FactoryPhysicsProp>(Capacity);
        FactoryCraneLoad load;
        int packedCount;
        float stackHeight;
        internal bool Active => game && !game.MultiplayerPrototype;
        internal bool Ready => packedCount == Capacity;
        bool Accepting => Active && isActiveAndEnabled && !Ready;
        internal FactoryInteractable Target => Accepting && pickup.isActiveAndEnabled ? pickup : null;
        internal string WaitingPrompt => $"PALLET  {packedCount}/{Capacity}";

        void Awake() => load = GetComponent<FactoryCraneLoad>();

        internal bool PackFromHand(CardboardFactoryGame owner)
        {
            if (!Accepting || owner != game || !owner.HasPart) return false;
            return Pack(owner.MakeLoosePart(false));
        }

        internal bool TossFromHand(CardboardFactoryGame owner)
        {
            if (!Accepting || owner != game || !owner.HasPart || !owner.ActionLens) return false;
            var gear = owner.MakeLoosePart(true);
            if (!gear) return false;
            var lens = owner.ActionLens;
            var launch = lens.TransformPoint(new Vector3(-.28f, -.28f, .64f));
            // A just-picked-up gear can still be flying in from the collection tray.
            if ((gear.Body.position - launch).sqrMagnitude > .45f * .45f)
            {
                gear.transform.position = launch;
                gear.Body.position = launch;
            }
            var landing = transform.TransformPoint(new Vector3(0f, .30f, 0f));
            Vector3 offset = landing - gear.Body.position;
            float time = Mathf.Clamp(.22f + offset.magnitude * .09f, .28f, .58f);
            gear.Body.linearVelocity = offset / time - Physics.gravity * (.5f * time);
            return true;
        }

        void OnTriggerEnter(Collider other) => Catch(other);
        void OnTriggerStay(Collider other) => Catch(other);

        void Catch(Collider other)
        {
            var body = other.attachedRigidbody;
            if (Accepting && body && !body.isKinematic && body.linearVelocity.y <= .45f && body.TryGetComponent(out FactoryPhysicsProp prop))
                Pack(prop);
        }

        void LateUpdate()
        {
            var target = Target;
            bool selected = target && game.HasPart && game.Focus == target && !game.PlayerBlocked && !game.CaptureActive;
            foreach (var shell in outline) shell.enabled = selected;
            if (!counter.gameObject.activeSelf || !game.ActionLens) return;
            float height = Ready ? load.PackedHeight + .60f : Mathf.Max(1.55f, stackHeight + .75f);
            Vector3 position = transform.position + Vector3.up * height;
            Vector3 away = Vector3.ProjectOnPlane(position - game.ActionLens.position, Vector3.up);
            if (away.sqrMagnitude > .0001f)
                counter.transform.SetPositionAndRotation(position, Quaternion.LookRotation(away));
        }

        bool Pack(FactoryPhysicsProp prop)
        {
            if (!prop || !prop.workbenchPart || prop.IsHeld || prop.Packed || !Accepting) return false;
            prop.Packed = true;
            gears.Add(prop);
            packedCount++;
            if (Ready)
            {
                ClearStagedGears();
                load.ReleaseForTransport();
                RefreshControls();
                game.Toast("PALLET READY FOR THE CRANE", 3);
                return true;
            }
            if (packedGearMaterial)
                foreach (var renderer in prop.GetComponentsInChildren<MeshRenderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = packedGearMaterial;
                    renderer.sharedMaterials = materials;
                }
            Restack();
            return true;
        }

        internal void Restack()
        {
            Vector2 heights = Vector2.one * .20f;
            for (int i = 0; i < gears.Count; i++)
            {
                var gear = gears[i];
                var body = gear.Body;
                if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.detectCollisions = false;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                var box = gear.GetComponent<BoxCollider>();
                int column = i % 2;
                float thickness = box.size.z * gear.transform.lossyScale.z;
                var rotation = Quaternion.Euler(90f, 0f, 0f);
                gear.transform.SetParent(transform, true);
                Vector3 center = new Vector3(column == 0 ? -.44f : .44f, heights[column] + thickness * .5f, 0f);
                gear.transform.SetLocalPositionAndRotation(center - rotation * Vector3.Scale(box.center, gear.transform.localScale), rotation);
                body.position = gear.transform.position;
                body.rotation = gear.transform.rotation;
                heights[column] += thickness + .017f;
            }
            stackHeight = Mathf.Max(heights.x, heights.y);
            RefreshControls();
        }

        void RefreshControls()
        {
            intake.enabled = Active && !Ready;
            pickup.enabled = Active && !Ready;
            pickup.prompt = $"E - PLACE GEAR  /  LMB - TOSS   {packedCount}/{Capacity}";
            counter.text = $"{packedCount}/{Capacity}";
            counter.gameObject.SetActive(Active);
        }

        internal void Clear()
        {
            packedCount = 0;
            ClearStagedGears();
            Restack();
        }

        void ClearStagedGears()
        {
            foreach (var gear in gears)
            {
                if (!gear) continue;
                gear.gameObject.SetActive(false);
                Destroy(gear.gameObject);
            }
            gears.Clear();
            Restack();
        }
    }
}
