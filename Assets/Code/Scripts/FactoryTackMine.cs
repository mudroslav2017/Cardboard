using UnityEngine;

namespace Cardboard
{
    internal sealed class FactoryTackMine : MonoBehaviour
    {
        static Mesh pointMesh;
        [SerializeField] Transform spike;
        [SerializeField] Collider baseCollider;
        [SerializeField] FactoryInteractable pickup;
        [SerializeField] FactoryTackYard yard;
        Vector3 home;
        Quaternion homeRotation;
        [SerializeField] bool homeArmed;
        bool spent;

        [field: SerializeField] internal Rigidbody Body { get; private set; }
        internal bool Armed { get; private set; }

        void Awake()
        {
            home = transform.position;
            homeRotation = transform.rotation;
            SetArmed(homeArmed);
        }

        internal static FactoryTackMine Create(FactoryTackYard yard, Transform parent, Vector3 position,
            Material paper, Material edge, bool armed)
        {
            var root = CardboardArt.Group(armed ? "Outdoor armed tack" : "Folded thumbtack", parent, position);
            var item = root.gameObject.AddComponent<FactoryTackMine>();
            item.yard = yard;
            item.homeArmed = armed;

            var cap = Part("Layered cardboard tack cap", PrimitiveType.Cylinder, root, Vector3.zero,
                new Vector3(.42f, .039f, .42f), paper);
            cap.GetComponent<Collider>().enabled = false;
            var plate = root.gameObject.AddComponent<BoxCollider>();
            plate.size = new Vector3(.38f, .078f, .38f);
            item.baseCollider = plate;
            var rim = Part("Corrugated cap edge", PrimitiveType.Cylinder, root, new Vector3(0, -.024f, 0),
                new Vector3(.425f, .013f, .425f), edge);
            rim.GetComponent<Collider>().enabled = false;
            item.spike = CardboardArt.Group("Hinged point", root, new Vector3(0, .051f, 0));
            var point = CardboardArt.Group("Tapered cardboard point", item.spike, Vector3.zero);
            point.localRotation = Quaternion.Euler(-90f, 0, 0);
            if (!pointMesh)
            {
                pointMesh = FactoryKitchenSlice.CreateMesh(new[] { new Vector2(-.028f, 0f), new Vector2(.028f, 0f), new Vector2(0f, .18f) }, .035f);
                pointMesh.name = "Cardboard tack point";
            }
            point.gameObject.AddComponent<MeshFilter>().sharedMesh = pointMesh;
            var pointRenderer = point.gameObject.AddComponent<MeshRenderer>();
            pointRenderer.sharedMaterials = new[] { edge, paper };
            CardboardSurface.Configure(pointRenderer);

            item.Body = root.gameObject.AddComponent<Rigidbody>();
            item.Body.mass = .34f;
            item.Body.interpolation = RigidbodyInterpolation.Interpolate;
            item.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            item.pickup = root.gameObject.AddComponent<FactoryInteractable>();
            item.pickup.action = FactoryAction.TackMine;
            item.SetArmed(armed);
            return item;
        }

        static Transform Part(string name, PrimitiveType shape, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            CardboardSurface.Configure(renderer);
            return part.transform;
        }

        internal void SetArmed(bool value)
        {
            Armed = value;
            spike.localRotation = Quaternion.Euler(value ? 0f : 90f, 0f, 0f);
            pickup.prompt = value ? "E - PICK UP ARMED TACK" : "E - PICK UP THUMBTACK";
        }

        internal void Grip()
        {
            if (!Body.isKinematic) Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            Body.interpolation = RigidbodyInterpolation.None;
            Body.isKinematic = true;
            baseCollider.enabled = false;
        }

        internal void Release(Vector3 velocity)
        {
            Body.position = transform.position;
            Body.rotation = transform.rotation;
            Body.isKinematic = false;
            baseCollider.enabled = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.linearVelocity = velocity;
        }

        internal void ResetMine()
        {
            gameObject.SetActive(true);
            transform.SetPositionAndRotation(home, homeRotation);
            Release(Vector3.zero);
            Body.angularVelocity = Vector3.zero;
            spent = false;
            SetArmed(homeArmed);
        }

        internal bool TryStepOn(CardboardRunner worker, Vector3 firstFoot, Vector3 lastFoot, float footRadius)
        {
            if (!gameObject.activeInHierarchy || !Armed || spent || yard.Held == this ||
                Vector3.Dot(Body.rotation * Vector3.up, Vector3.up) < .74f || Mathf.Abs(Body.linearVelocity.y) > 1.1f)
                return false;

            Vector3 plate = Body.position;
            Vector3 offset = Vector3.ProjectOnPlane(firstFoot - plate, Vector3.up);
            Vector3 step = Vector3.ProjectOnPlane(lastFoot - firstFoot, Vector3.up);
            float t = step.sqrMagnitude > .000001f ? Mathf.Clamp01(-Vector3.Dot(offset, step) / step.sqrMagnitude) : 0f;
            float reach = .22f + footRadius;
            if ((offset + step * t).sqrMagnitude > reach * reach) return false;
            float height = Mathf.Lerp(firstFoot.y, lastFoot.y, t) - plate.y;
            if (height < -.14f || height > .23f || !yard.Spring(worker, plate)) return false;

            spent = true;
            gameObject.SetActive(false);
            return true;
        }
    }
}
