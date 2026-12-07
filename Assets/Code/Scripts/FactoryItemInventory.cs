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
        const float TransitionSeconds = .54f;
        [SerializeField] FactoryInventorySlot view;
        [SerializeField] Transform row;
        [SerializeField] Transform[] slots;
        [SerializeField] MeshRenderer[] outlines;
        readonly Item[] items = new Item[Capacity];
        readonly Quaternion[] savedGrip = new Quaternion[Capacity];
        readonly Transform[] previews = new Transform[Capacity];
        readonly float[] emphasis = new float[Capacity];
        MaterialPropertyBlock outlineProperties;
        Transform equipped;
        int selected = -1, equippedSlot = -1;
        float hideProgress;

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
            if (!game || game.MultiplayerPrototype) return;
            SyncEquippedItem(game);
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.anyKey.wasPressedThisFrame || !view.Visible || hideProgress > 0f ||
                game.CaptureActive || CardboardMarker.DrawingMode || HideDuringActivity(game)) return;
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
            SyncEquippedItem(game);
            if (equippedSlot < 0 && (equipped || game.HandsBusy)) return;

            int previousSlot = equippedSlot;
            if (previousSlot >= 0)
            {
                var previous = DescribeHeldItem(game);
                items[previousSlot] = previous;
                savedGrip[previousSlot] = Quaternion.Inverse(lens.rotation) * equipped.rotation;
                previous.Stow?.Invoke();
                equipped.gameObject.SetActive(false);
                equipped = null;
                equippedSlot = -1;
            }
            selected = slot;
            if (slot == previousSlot || !items[slot].Available) return;

            var incoming = items[slot];
            if (!incoming.Object.IsChildOf(lens))
            {
                // A stored rigidbody may be in another room by the time the slot is selected.
                Vector3 grip = lens.TransformPoint(new Vector3(0f, -.23f, 1.12f));
                var heading = lens.rotation * savedGrip[slot];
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
            if (HeldObject(game) != incoming.Object)
            {
                incoming.Object.gameObject.SetActive(false);
                return;
            }
            equipped = incoming.Object;
            equippedSlot = slot;
        }

        static Transform HeldObject(CardboardFactoryGame game)
        {
            if (game.HeldGear) return game.HeldGear;
            var carry = game.objectCarry;
            if (carry && carry.Held) return carry.Held.transform;
            if (carry && carry.HeldLauncher) return carry.HeldLauncher.transform;
            if (carry && carry.HeldWaterTool) return carry.HeldWaterTool.transform;
            if (game.tackYard && game.tackYard.Held) return game.tackYard.Held.transform;
            if (game.production && game.production.HeldItem) return game.production.HeldItem;
            return game.lunch && game.lunch.LocalCarrying ? game.lunch.tray : null;
        }

        static Item DescribeHeldItem(CardboardFactoryGame game)
        {
            var held = game.GearForInventory();
            if (!held.Object && game.objectCarry) held = game.objectCarry.ItemForInventory();
            if (!held.Object && game.tackYard) held = game.tackYard.ItemForInventory();
            if (!held.Object && game.production) held = game.production.ItemForInventory();
            if (!held.Object && game.lunch) held = game.lunch.ItemForInventory();
            return held;
        }

        void SyncEquippedItem(CardboardFactoryGame game)
        {
            for (int i = 0; i < items.Length; i++)
                if (i != equippedSlot && !items[i].Available && previews[i]) RemoveItem(i);

            var held = HeldObject(game);
            if (held != equipped || !held)
            {
                if (equippedSlot >= 0) RemoveItem(equippedSlot);
                equipped = held;
                equippedSlot = -1;
            }
            if (!held || equippedSlot >= 0) return;

            int slot = selected >= 0 && !items[selected].Available
                ? selected
                : Array.FindIndex(items, item => !item.Available);
            if (slot < 0) return;
            var item = DescribeHeldItem(game);
            if (!item.Available) return;
            items[slot] = item;
            equippedSlot = selected = slot;
            RefreshHeldPreview();
        }

        internal void RefreshHeldPreview()
        {
            if (equippedSlot < 0 || !equipped) return;
            ClearPreview(equippedSlot);
            previews[equippedSlot] = CreatePreview(equipped, slots[equippedSlot]);
        }

        void RemoveItem(int index)
        {
            items[index] = default;
            ClearPreview(index);
        }

        internal void Clear()
        {
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (i != equippedSlot && item.Object)
                {
                    if (item.Reset != null) item.Reset();
                    else item.Object.gameObject.SetActive(true);
                }
                RemoveItem(i);
                emphasis[i] = 0;
            }
            equipped = null;
            selected = equippedSlot = -1;
            hideProgress = 0f;
        }

        static bool HideDuringActivity(CardboardFactoryGame game) => game.PlayerBlocked || game.RatActionActive ||
            (game.production && game.production.Processing) ||
            (game.craneJob && game.craneJob.HoldsPlayer) || (game.kitchen && game.kitchen.UsingCookingTools) ||
            (CardboardRunner.Player && CardboardRunner.Player.InSewer);

        void LateUpdate()
        {
            var game = view.game;
            bool visible = view.Visible && game && !game.MultiplayerPrototype && !game.FilmActive;
            if (visible)
            {
                hideProgress = Mathf.MoveTowards(hideProgress, HideDuringActivity(game) ? 1f : 0f,
                    Time.unscaledDeltaTime / TransitionSeconds);
                visible = hideProgress < 1f;
            }
            row.gameObject.SetActive(visible);
            if (!visible) return;

            const float depth = .65f;
            float halfHeight = depth * Mathf.Tan(view.overlay.fieldOfView * Mathf.Deg2Rad * .5f);
            float halfWidth = halfHeight * view.lens.aspect;
            float size = Mathf.Min(halfHeight * .245f, halfWidth / 4.65f);
            float gather = Mathf.InverseLerp(0f, .52f, hideProgress);
            float flight = Mathf.InverseLerp(.52f, 1f, hideProgress);
            float back = gather - 1f;
            float spread = -back * back * (2.05f * back + 1.05f);
            float anticipation = Mathf.Sin(Mathf.PI * Mathf.Clamp01(flight / .42f)) * size * .43f;
            float drop = halfHeight * .83f * flight * flight * flight;
            row.localPosition = new Vector3(0, -halfHeight + size * .82f + halfHeight * .038f + anticipation - drop, depth)
                + view.InertialOffset;
            row.localRotation = Quaternion.Euler(20f + view.InertialTilt.x, view.InertialTilt.y, view.InertialTilt.z);
            outlineProperties ??= new MaterialPropertyBlock();
            outlineProperties.SetVector("_PixelStep", new Vector4(2f / Mathf.Max(1, view.lens.pixelWidth),
                2f / Mathf.Max(1, view.lens.pixelHeight), 0, 0));
            for (int i = 0; i < slots.Length; i++)
            {
                emphasis[i] = Mathf.Lerp(emphasis[i], i == selected ? 1f : 0f, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                float index = i - 2f;
                slots[i].localPosition = new Vector3(index * size * 1.70f * spread, emphasis[i] * size * .14f * (1f - gather),
                    Mathf.Abs(index) * size * .21f * gather);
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
            var holder = CardboardArt.Group("Inventory item preview", slot, new Vector3(0f, .05f, -.34f));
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
