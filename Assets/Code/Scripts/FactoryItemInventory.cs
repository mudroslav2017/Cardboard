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
        const float TransitionSeconds = .80f;
        const float MarkerSlideSeconds = .48f;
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
        Transform sewerPreview;
        int selected = -1, equippedSlot = -1;
        int surfaceSelection;
        bool sewerKit;
        float hideProgress, markerSlide;
        internal bool SewerToolsEquipped => !sewerKit || selected == 0;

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
            RefreshSewerKit(game);
            if (!view.Visible ||
                game.CaptureActive || game.RatActionActive || CardboardMarker.DrawingMode || HideDuringActivity(game)) return;
            var keyboard = Keyboard.current;
            if (keyboard?.digit1Key.wasPressedThisFrame == true) Select(0);
            else if (keyboard?.digit2Key.wasPressedThisFrame == true) Select(1);
            else if (keyboard?.digit3Key.wasPressedThisFrame == true) Select(2);
            else if (keyboard?.digit4Key.wasPressedThisFrame == true) Select(3);
            else if (keyboard?.digit5Key.wasPressedThisFrame == true) Select(4);
            else if (Mouse.current is { } mouse && !(game.kitchen && game.kitchen.KnifeHeld))
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll < -.01f) Select((selected + 1) % Capacity);
                else if (scroll > .01f) Select(selected <= 0 ? Capacity - 1 : selected - 1);
            }
        }

        internal void Select(int slot)
        {
            var game = view.game;
            var lens = game.ActionLens;
            if (!lens) return;
            SyncEquippedItem(game);
            if (equippedSlot < 0 && (equipped || game.HandsBusy)) return;

            int previousSlot = equippedSlot;
            StowEquipped(game, lens);
            selected = slot;
            if (slot != previousSlot) EquipSlot(game, lens, slot);
        }

        internal bool TryPickUp(Func<bool> pickUp)
        {
            var game = view.game;
            var lens = game.ActionLens;
            if (!lens || game.PlayerBlocked || game.CaptureActive) return false;
            SyncEquippedItem(game);
            RefreshSewerKit(game);
            if (FindPickupSlot() < 0)
            {
                game.Toast("INVENTORY IS FULL.", 1.5f);
                return false;
            }

            int previousSlot = equippedSlot;
            if (previousSlot < 0 && (equipped || game.HandsBusy)) return false;
            StowEquipped(game, lens);
            if (!pickUp())
            {
                if (previousSlot >= 0) EquipSlot(game, lens, previousSlot);
                return false;
            }

            SyncEquippedItem(game);
            return true;
        }

        void EquipSlot(CardboardFactoryGame game, Transform lens, int slot)
        {
            if (sewerKit && slot == 0 || !items[slot].Available) return;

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

        void StowEquipped(CardboardFactoryGame game, Transform lens)
        {
            if (equippedSlot < 0 || !equipped || !lens) return;
            var item = DescribeHeldItem(game);
            if (!item.Object) return;
            items[equippedSlot] = item;
            savedGrip[equippedSlot] = Quaternion.Inverse(lens.rotation) * equipped.rotation;
            item.Stow?.Invoke();
            equipped.gameObject.SetActive(false);
            equipped = null;
            equippedSlot = -1;
        }

        void RefreshSewerKit(CardboardFactoryGame game)
        {
            bool underground = game.ratHunt && CardboardRunner.Player && CardboardRunner.Player.InSewer;
            if (sewerKit == underground) return;
            sewerKit = underground;
            if (sewerKit)
            {
                surfaceSelection = selected;
                StowEquipped(game, game.ActionLens);
                selected = 0;
                if (!sewerPreview)
                {
                    sewerPreview = CardboardArt.Group("Sewer tool kit preview", slots[0], Vector3.zero);
                    sewerPreview.gameObject.layer = FactoryInventorySlot.Layer;
                    CreatePreview(game.ratHunt.grabber, sewerPreview, new Vector3(.20f, .05f, -.34f), .45f);
                    CreatePreview(game.ratHunt.basket, sewerPreview, new Vector3(-.23f, -.04f, -.34f), .43f);
                }
            }
            else if (selected == 0) selected = surfaceSelection;
            if (sewerPreview) sewerPreview.gameObject.SetActive(sewerKit);
            if (previews[0]) previews[0].gameObject.SetActive(!sewerKit);
        }

        internal static Transform HeldObject(CardboardFactoryGame game)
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

            int slot = FindPickupSlot();
            if (slot < 0) return;
            var item = DescribeHeldItem(game);
            if (!item.Available) return;
            items[slot] = item;
            equippedSlot = selected = slot;
            RefreshHeldPreview();
        }

        int FindPickupSlot()
        {
            int first = sewerKit ? 1 : 0;
            return selected >= first && !items[selected].Available ? selected :
                Array.FindIndex(items, first, item => !item.Available);
        }

        internal void RefreshHeldPreview()
        {
            if (equippedSlot < 0 || !equipped) return;
            ClearPreview(equippedSlot);
            var slot = slots[equippedSlot];
            var position = new Vector3(0f, .05f, -.34f);
            var icon = FactoryItemIcons.ForItem(view.game, equipped);
            previews[equippedSlot] = icon
                ? CreateIconPreview(icon, slot, position)
                : CreatePreview(equipped, slot, position, .82f);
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
            sewerKit = false;
            if (sewerPreview) sewerPreview.gameObject.SetActive(false);
            hideProgress = markerSlide = 0f;
        }

        static bool HideDuringActivity(CardboardFactoryGame game) => game.PlayerBlocked ||
            (game.production && game.production.Processing) ||
            (game.craneJob && game.craneJob.HoldsPlayer) || (game.kitchen && game.kitchen.UsingCookingTools) ||
            (game.RatActionActive && !(CardboardRunner.Player && CardboardRunner.Player.InSewer));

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
            float size = Mathf.Min(halfHeight * .245f, halfWidth / 4.65f) * .75f;
            markerSlide = Mathf.MoveTowards(markerSlide, CardboardMarker.DrawingMode ? 1f : 0f, Time.unscaledDeltaTime / MarkerSlideSeconds);
            float markerShift = halfWidth * .25f * (1f - BackRemainder(Mathf.SmoothStep(0f, 1f, markerSlide)));
            float gather = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .52f, hideProgress));
            float flight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.52f, 1f, hideProgress));
            float spread = BackRemainder(gather);
            float anticipation = Mathf.Sin(Mathf.PI * Mathf.SmoothStep(0f, 1f, flight / .42f)) * size * .34f;
            float drop = halfHeight * .83f * flight * flight;
            row.localPosition = new Vector3(-markerShift, -halfHeight + size * .82f + halfHeight * .038f + anticipation - drop, depth)
                + view.InertialOffset;
            row.localRotation = Quaternion.Euler(20f + view.InertialTilt.x, view.InertialTilt.y, view.InertialTilt.z);
            outlineProperties ??= new MaterialPropertyBlock();
            outlineProperties.SetVector("_PixelStep", new Vector4(2f / Mathf.Max(1, view.lens.pixelWidth),
                2f / Mathf.Max(1, view.lens.pixelHeight), 0, 0));
            for (int i = 0; i < slots.Length; i++)
            {
                emphasis[i] = Mathf.Lerp(emphasis[i], i == selected ? 1f : 0f, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
                float index = i - 2f;
                slots[i].localPosition = new Vector3(index * size * 1.70f * spread, emphasis[i] * size * .14f * (1f - gather),
                    Mathf.Abs(index) * size * .21f * gather);
                slots[i].localScale = Vector3.one * size * (1f + emphasis[i] * .06f);
                outlineProperties.SetFloat("_OutlinePixels", 3.5f + emphasis[i] * 1.5f);
                outlines[i].SetPropertyBlock(outlineProperties);
            }
        }

        static float BackRemainder(float progress)
        {
            float back = progress - 1f;
            return -back * back * (1.72f * back + .72f);
        }

        void ClearPreview(int index)
        {
            if (!previews[index]) return;
            previews[index].gameObject.SetActive(false);
            Destroy(previews[index].gameObject);
            previews[index] = null;
        }

        Transform CreateIconPreview(Sprite icon, Transform slot, Vector3 position)
        {
            var holder = CardboardArt.Group("Inventory item icon", slot, position);
            holder.gameObject.layer = FactoryInventorySlot.Layer;
            holder.gameObject.AddComponent<MeshFilter>().sharedMesh = view.marker.GetComponent<MeshFilter>().sharedMesh;
            var renderer = holder.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = view.marker.GetComponent<MeshRenderer>().sharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var surface = new MaterialPropertyBlock();
            surface.SetTexture("_BaseMap", icon.texture);
            renderer.SetPropertyBlock(surface);
            var size = icon.rect.size;
            float scale = .96f / Mathf.Max(size.x, size.y);
            holder.localScale = new Vector3(size.x * scale, size.y * scale, 1f);
            return holder;
        }

        static Transform CreatePreview(Transform item, Transform slot, Vector3 position, float size)
        {
            var holder = CardboardArt.Group("Inventory item preview", slot, position);
            holder.gameObject.layer = FactoryInventorySlot.Layer;
            var model = CardboardArt.Group("Item meshes", holder, Vector3.zero);
            holder.localRotation = Quaternion.Euler(12, -16, 0);
            var bounds = CardboardArt.MeshBounds(item, includeInactiveRoot: true);
            model.localPosition = -bounds.center;
            holder.localScale = Vector3.one * (size / Mathf.Max(.01f, bounds.size.x, bounds.size.y, bounds.size.z));
            foreach (var filter in item.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!CardboardArt.IsVisibleChild(filter.transform, item) || !filter.sharedMesh ||
                    !filter.TryGetComponent(out MeshRenderer source) || !source.enabled) continue;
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
