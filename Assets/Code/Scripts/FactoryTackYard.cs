using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardboard
{
    public sealed class FactoryTackYard : MonoBehaviour
    {
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] Transform wall;
        [SerializeField] Material cardboard, edge;

        static readonly Vector3 CarryOffset = new Vector3(.26f, -.34f, .86f);
        [SerializeField] FactoryTackMine[] mines = new FactoryTackMine[4];
        [SerializeField] Transform yard;
        Vector3 wallPosition, wallScale;
        int pickupFrame;
        FactoryPickupMotion pickupMotion;

        internal FactoryTackMine Held { get; private set; }
        internal bool IsPlayable => game && !game.MultiplayerPrototype && !game.MenuActive && !game.Ended &&
            !game.CaptureActive && !game.FilmActive;

        void Awake()
        {
            wallPosition = wall.localPosition - Vector3.up * 1.14f;
            wallScale = wall.localScale + Vector3.up * 2.28f;
        }

#if UNITY_EDITOR
        public void BakeSceneObjects()
        {
            if (yard) return;
            wallPosition = wall.localPosition;
            wallScale = wall.localScale;
            yard = CardboardArt.Group("Open-air yard behind the crane workshop", transform, Vector3.zero);
            float doorway = wallPosition.x;
            float wallZ = wallPosition.z;
            float yardX = doorway - 2.19f;
            for (int side = -1; side <= 1; side += 2)
                Block("Cardboard doorway jamb", new Vector3(doorway + side * 1.77f, 1.14f, wallZ), new Vector3(.72f, 2.28f, .37f), cardboard, 8);
            Block("Outdoor cardboard apron", new Vector3(yardX, -.12f, -28.42f), new Vector3(7.92f, .24f, 8.18f), cardboard, 8);
            for (int side = -1; side <= 1; side += 2)
                Block("Side yard barrier", new Vector3(yardX + side * 3.90f, .53f, -28.55f), new Vector3(.22f, 1.06f, 7.84f), edge, 8);
            Block("Far yard barrier", new Vector3(yardX, .53f, -32.40f), new Vector3(7.95f, 1.06f, .24f), edge, 8);
            Block("Cardboard tack crate", new Vector3(8.15f, .28f, -4.18f), new Vector3(.62f, .56f, .59f), cardboard, 0);

            mines[0] = FactoryTackMine.Create(this, yard, new Vector3(8.15f, .608f, -4.18f), cardboard, edge, false);
            mines[1] = FactoryTackMine.Create(this, yard, new Vector3(12.77f, .047f, -26.32f), cardboard, edge, true);
            mines[2] = FactoryTackMine.Create(this, yard, new Vector3(9.92f, .047f, -28.06f), cardboard, edge, true);
            mines[3] = FactoryTackMine.Create(this, yard, new Vector3(11.62f, .047f, -30.16f), cardboard, edge, true);
            ShowYard(true);
        }

        void Block(string name, Vector3 position, Vector3 size, Material material, int layer)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.layer = layer;
            part.transform.SetParent(yard, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            CardboardSurface.Configure(renderer);
        }

#endif

        void ShowYard(bool open)
        {
            yard.gameObject.SetActive(open);
            wall.localPosition = wallPosition + (open ? Vector3.up * 1.14f : Vector3.zero);
            wall.localScale = wallScale - (open ? Vector3.up * 2.28f : Vector3.zero);
        }

        internal void ResetYard()
        {
            foreach (var fall in game.GetComponentsInChildren<FactoryTackFall>(true)) fall.ResetFall();
            if (game.MultiplayerPrototype)
            {
                if (yard && yard.gameObject.activeSelf)
                {
                    ReleaseHeld(false);
                    ShowYard(false);
                }
                return;
            }
            if (!yard) return;
            ShowYard(true);
            Held = null;
            foreach (var mine in mines) mine.ResetMine();
        }

        internal bool Take(FactoryTackMine mine)
        {
            if (!IsPlayable || !mine || game.HandsBusy || game.HasPart || !game.ActionLens) return false;
            Held = mine;
            pickupFrame = Time.frameCount;
            pickupMotion.Begin(Held.transform);
            Held.Grip();
            if (CardboardMarker.Instance) CardboardMarker.Instance.SetDrawingMode(false);
            return true;
        }

        internal bool ArmHeld()
        {
            if (!Held || Held.Armed) return false;
            Held.SetArmed(true);
            return true;
        }

        internal FactoryItemInventory.Item ItemForInventory()
        {
            var mine = Held;
            return mine ? new FactoryItemInventory.Item(mine.transform, () => Held = null, () => Take(mine)) : default;
        }

        internal void ReleaseHeld(bool thrown)
        {
            var mine = Held;
            if (!mine) return;
            Held = null;
            var lens = game.ActionLens;
            Vector3 velocity = Vector3.zero;
            if (lens)
            {
                if (thrown) velocity = lens.forward * FactoryObjectCarry.ThrowSpeed(mine.Body.mass);
                else mine.transform.rotation = Quaternion.Euler(0, lens.eulerAngles.y, 0);
            }
            mine.Release(velocity);
            if (thrown) mine.Body.angularVelocity = mine.transform.right * 4f;
        }

        void Update()
        {
            if (game.MultiplayerPrototype)
            {
                if (yard && yard.gameObject.activeSelf) ResetYard();
                return;
            }
            if (!IsPlayable || !Held || game.PlayerBlocked || pickupFrame == Time.frameCount) return;
            var mouse = Mouse.current;
            if (mouse == null || !Application.isFocused) return;
            if (mouse.rightButton.wasPressedThisFrame) ReleaseHeld(false);
            else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked) ReleaseHeld(true);
        }

        void LateUpdate()
        {
            if (IsPlayable && Held && !game.CameraOverride) PoseHeld(Time.deltaTime);
        }

        void PoseHeld(float dt)
        {
            var lens = game.ActionLens;
            if (!lens) return;
            Vector3 position = lens.TransformPoint(CarryOffset);
            Quaternion rotation = lens.rotation * Quaternion.Euler(20f, -20f, -9f);
            var pose = pickupMotion.Advance(position, rotation, dt);
            Held.transform.SetPositionAndRotation(pose.position, pose.rotation);
            Held.Body.position = pose.position;
            Held.Body.rotation = pose.rotation;
        }

        internal bool CheckFootstep(CardboardRunner worker, CharacterController controller,
            Vector3 before, Vector3 after, float visualJump)
        {
            if (!IsPlayable || !yard) return false;
            Vector3 foot = controller.transform.TransformVector(controller.center - Vector3.up * (controller.height * .5f));
            foot.y += visualJump;
            foreach (var mine in mines)
                if (mine.TryStepOn(worker, before + foot, after + foot, controller.radius)) return true;
            return false;
        }

        internal bool Spring(CardboardRunner worker, Vector3 position)
        {
            if (worker.IsTackDown || game.EndingBusy || game.IntroBusy ||
                worker.isPlayer && (worker.InSewer || game.PlayerBlocked || (game.craneJob && game.craneJob.HoldsPlayer))) return false;
            if (worker.isPlayer)
            {
                ReleaseHeld(false);
                if (game.objectCarry && (game.objectCarry.Held || game.objectCarry.HeldWaterTool || game.objectCarry.HeldLauncher))
                    game.objectCarry.Release(false);
                if (game.HasPart) game.ReleasePart(false);
                if (game.production) game.production.CancelPlayer();
                if (game.lunch && game.lunch.LocalCarrying) game.lunch.CancelCarry();
            }
            var fall = worker.TackFall;
            if (!fall) fall = worker.TackFall = worker.gameObject.AddComponent<FactoryTackFall>();
            fall.Launch(worker, position);
            game.PlayCaptureSound("impact");
            return true;
        }
    }
}
