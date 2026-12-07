using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Cardboard
{
    [DefaultExecutionOrder(181)]
    public sealed class FactoryItemInventory : MonoBehaviour
    {
        const int Capacity = 5;
        [SerializeField] FactoryInventorySlot view;
        [SerializeField] Transform row;
        [SerializeField] Transform[] slots;
        [SerializeField] MeshRenderer[] outlines;
        readonly Item[] items = new Item[Capacity];
        readonly Quaternion[] savedGrip = new Quaternion[Capacity];
        readonly Transform[] previews = new Transform[Capacity];
        readonly float[] emphasis = new float[Capacity];
        MaterialPropertyBlock outlineProperties;
        int selected = -1;

        internal readonly struct Item
        {
            public readonly Transform Object;
            public readonly Action Stow, Equip, Reset;
            readonly Func<bool> available;
            public bool Available => Object && (available == null || available());

            public Item(Transform item, Action stow, Action equip, Action reset = null, Func<bool> available = null)
            {
                Object = item;
                Stow = stow;
                Equip = equip;
                Reset = reset;
                this.available = available;
            }
        }

        void Update()
        {
            var game = view.game;
            var keyboard = Keyboard.current;
            if (!game || keyboard == null || !keyboard.anyKey.wasPressedThisFrame || game.MultiplayerPrototype || game.PlayerBlocked || game.CaptureActive ||
                CardboardMarker.DrawingMode || (game.craneJob && game.craneJob.HoldsPlayer)) return;
            if (keyboard.digit1Key.wasPressedThisFrame) Select(0);
            else if (keyboard.digit2Key.wasPressedThisFrame) Select(1);
            else if (keyboard.digit3Key.wasPressedThisFrame) Select(2);
            else if (keyboard.digit4Key.wasPressedThisFrame) Select(3);
            else if (keyboard.digit5Key.wasPressedThisFrame) Select(4);
        }

        internal void Select(int slot)
        {
            var game = view.game;
            var lens = game.ActionLens;
            if (!lens) return;
            var held = game.GearForInventory();
            if (!held.Object && game.objectCarry) held = game.objectCarry.ItemForInventory();
            if (!held.Object && game.tackYard) held = game.tackYard.ItemForInventory();
            if (!held.Object && game.production) held = game.production.ItemForInventory();
            if (!held.Object && game.lunch) held = game.lunch.ItemForInventory();
            if (!held.Object && game.HandsBusy) return;

            var incoming = items[slot];
            var incomingGrip = savedGrip[slot];
            ClearPreview(slot);
            if (held.Object)
            {
                previews[slot] = CreatePreview(held.Object, slots[slot]);
                savedGrip[slot] = Quaternion.Inverse(lens.rotation) * held.Object.rotation;
                held.Stow?.Invoke();
                held.Object.gameObject.SetActive(false);
            }
            items[slot] = held;
            selected = slot;
            if (incoming.Available)
            {
                if (!incoming.Object.IsChildOf(lens))
                {
                    // The stored rigidbody may be in another room by the time the slot is selected.
                    Vector3 grip = lens.TransformPoint(new Vector3(0f, -.23f, 1.12f));
                    var heading = lens.rotation * incomingGrip;
                    incoming.Object.SetPositionAndRotation(grip, heading);
                    if (incoming.Object.TryGetComponent(out Rigidbody body))
                    {
                        body.position = grip;
                        body.rotation = heading;
                        if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                    }
                }
                incoming.Object.gameObject.SetActive(true);
                incoming.Equip?.Invoke();
            }
        }

        internal void Clear()
        {
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (item.Object)
                {
                    if (item.Reset != null) item.Reset();
                    else item.Object.gameObject.SetActive(true);
                }
                items[i] = default;
                ClearPreview(i);
                emphasis[i] = 0;
            }
            selected = -1;
        }

        void LateUpdate()
        {
            var game = view.game;
            bool visible = view.Visible && game && !game.MultiplayerPrototype && !game.FilmActive;
            row.gameObject.SetActive(visible);
            if (!visible) return;

            const float depth = .65f;
            float halfHeight = depth * Mathf.Tan(view.overlay.fieldOfView * Mathf.Deg2Rad * .5f);
            float halfWidth = halfHeight * view.lens.aspect;
            float size = Mathf.Min(halfHeight * .245f, halfWidth / 4.65f);
            row.localPosition = new Vector3(0, -halfHeight + size * .82f + halfHeight * .038f, depth) + view.InertialOffset;
            row.localRotation = Quaternion.Euler(view.InertialTilt);
            outlineProperties ??= new MaterialPropertyBlock();
            outlineProperties.SetVector("_PixelStep", new Vector4(2f / Mathf.Max(1, view.lens.pixelWidth),
                2f / Mathf.Max(1, view.lens.pixelHeight), 0, 0));
            for (int i = 0; i < slots.Length; i++)
            {
                if (previews[i] && !items[i].Available)
                {
                    items[i] = default;
                    ClearPreview(i);
                }
                emphasis[i] = Mathf.Lerp(emphasis[i], i == selected ? 1f : 0f, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                slots[i].localPosition = new Vector3((i - 2) * size * 1.70f, emphasis[i] * size * .14f, 0f);
                slots[i].localScale = Vector3.one * size * (1f + emphasis[i] * .06f);
                outlineProperties.SetFloat("_OutlinePixels", 3.5f + emphasis[i] * 1.5f);
                outlines[i].SetPropertyBlock(outlineProperties);
            }
        }

        void ClearPreview(int index)
        {
            if (!previews[index]) return;
            previews[index].gameObject.SetActive(false);
            Destroy(previews[index].gameObject);
            previews[index] = null;
        }

        static Transform CreatePreview(Transform item, Transform slot)
        {
            var holder = CardboardArt.Group("Stored item preview", slot, new Vector3(0f, .05f, -.34f));
            holder.gameObject.layer = FactoryInventorySlot.Layer;
            var model = CardboardArt.Group("Item meshes", holder, Vector3.zero);
            holder.localRotation = Quaternion.Euler(12, -16, 0);
            var bounds = CardboardArt.MeshBounds(item);
            model.localPosition = -bounds.center;
            holder.localScale = Vector3.one * (.82f / Mathf.Max(.01f, bounds.size.x, bounds.size.y, bounds.size.z));
            foreach (var filter in item.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || !filter.TryGetComponent(out MeshRenderer source) || !source.enabled) continue;
                var local = item.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var part = CardboardArt.Group(filter.name, model, local.GetPosition());
                part.gameObject.layer = FactoryInventorySlot.Layer;
                part.localRotation = local.rotation;
                part.localScale = local.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var properties = new MaterialPropertyBlock();
                source.GetPropertyBlock(properties);
                renderer.SetPropertyBlock(properties);
            }
            return holder;
        }
    }
}
