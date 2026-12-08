using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cardboard
{
    // Socket positions keep the contact point at the jaws as the tool rotates.
    internal sealed class FactoryRatPickupMotion
    {
        internal const float GripTime = .46f, LiftTime = .82f, ReleaseTime = 1.16f;
        internal const float LandTime = 1.41f, EndTime = 1.69f;
        internal static readonly Vector3 JawSocket = new Vector3(-.119f, .105f, .75f);
        static readonly Quaternion Shaft = Quaternion.LookRotation(new Vector3(-.23f, .11f, 1));
        static readonly int[] Lanes = { 0, -1, 1, -2, 2 };
        const float DropHeight = .28f;

        readonly FactoryRatHunt hunt;
        readonly Vector3 grabberRest, basketRest;
        readonly Quaternion grabberRotation, basketRotation, leftRest, rightRest;
        GameObject[] slots;
        GripFollow grabberFollow, basketFollow;
        Pose grabberStart, basketStart;
        bool presentingPickup;
        int visualTarget;
        internal Transform Payload { get; private set; }
        internal GameObject[] BasketRats => slots;
        internal Pose BasketHome(Pose view) => new Pose(view.position + view.rotation * basketRest, view.rotation * basketRotation);

        internal FactoryRatPickupMotion(FactoryRatHunt hunt)
        {
            this.hunt = hunt;
            grabberRest = hunt.grabber.localPosition;
            grabberRotation = hunt.grabber.localRotation;
            basketRest = hunt.basket.localPosition;
            basketRotation = hunt.basket.localRotation;
            leftRest = hunt.leftJaw.localRotation;
            rightRest = hunt.rightJaw.localRotation;
        }

        internal void ShowContents(int count)
        {
            if (slots == null)
            {
                if (count == 0)
                {
                    foreach (var rat in hunt.basketContents) rat.SetActive(false);
                    return;
                }
                slots = new GameObject[FactoryRatHunt.Quota];
                for (int i = 0; i < slots.Length; i++)
                {
                    var item = i < hunt.basketContents.Length ? hunt.basketContents[i] :
                        Object.Instantiate(hunt.basketContents[i % hunt.basketContents.Length], hunt.basket, false);
                    item.transform.SetLocalPositionAndRotation(Slot(i), SlotRotation(i));
                    item.transform.localScale = Vector3.one * .64f;
                    slots[i] = item;
                }
            }
            for (int i = 0; i < slots.Length; i++) slots[i].SetActive(i < count);
        }

        internal void Rest(float dt = 0)
        {
            ClearPayload();
            presentingPickup = false;
            grabberFollow.Tick(hunt.grabber, grabberRest, grabberRotation, dt);
            basketFollow.Tick(hunt.basket, basketRest, basketRotation, dt);
            SetJaws(0);
        }

        struct GripFollow
        {
            Pose pose;
            Vector3 velocity, angularVelocity;
            bool sampled;

            internal void Tick(Transform tool, Vector3 home, Quaternion rotation, float dt)
            {
                var view = tool.parent;
                var goal = new Pose(view.TransformPoint(home), view.rotation * rotation);
                if (!sampled || dt <= 0 || dt > .12f || (goal.position - pose.position).sqrMagnitude > 1)
                {
                    pose = goal;
                    velocity = angularVelocity = Vector3.zero;
                    sampled = dt > 0;
                }
                else
                {
                    // Integrate the same damped grip as the instruction sheet in world space.
                    int steps = Mathf.CeilToInt(dt / .0125f);
                    float step = dt / steps;
                    for (int i = 0; i < steps; i++)
                    {
                        velocity += FactoryObjectCarry.GripAcceleration(goal.position - pose.position, velocity) * step;
                        pose.position += velocity * step;
                        angularVelocity += FactoryObjectCarry.GripTorque(goal.rotation, pose.rotation, angularVelocity) * step;
                        float radians = angularVelocity.magnitude;
                        if (radians > .0001f)
                            pose.rotation = Quaternion.AngleAxis(radians * step * Mathf.Rad2Deg, angularVelocity / radians) * pose.rotation;
                    }
                }
                tool.SetPositionAndRotation(pose.position, pose.rotation);
            }
        }

        internal void Present(FactoryRatTarget target, FactoryCoopRatPickup pickup, float time)
        {
            Transform view = hunt.grabber.parent;
            bool good = target.food == FactoryRatFood.LiveRat;
            if (!presentingPickup)
            {
                presentingPickup = true;
                grabberFollow = basketFollow = default;
                grabberStart = new Pose(hunt.grabber.localPosition, hunt.grabber.localRotation);
                basketStart = new Pose(hunt.basket.localPosition, hunt.basket.localRotation);
            }
            float basketMove = good ? Ease(time, GripTime, LiftTime) * (1 - Ease(time, LandTime, EndTime)) : 0;
            float settle = Ease(time, 0, GripTime);
            hunt.basket.SetLocalPositionAndRotation(Vector3.Lerp(
                Vector3.Lerp(basketStart.position, basketRest, settle), new Vector3(-.42f, -.315f, .91f), basketMove),
                Quaternion.Slerp(Quaternion.Slerp(basketStart.rotation, basketRotation, settle),
                    Quaternion.Euler(-28, -12, -4), basketMove));

            var source = pickup.Source;
            Vector3 holdOffset = Anchor(target.food);
            Vector3 contact = view.InverseTransformPoint(source.Position + source.Rotation * holdOffset);
            Vector3 atRest = grabberRest + grabberRotation * JawSocket;
            Quaternion reachRotation = Aim(contact - new Vector3(.54f, -.44f, .13f));
            Vector3 lifted = new Vector3(.19f, -.095f, 1.14f);
            Quaternion liftRotation = Aim(lifted - new Vector3(.34f, -.41f, .25f));
            float size = good ? Mathf.Lerp(1, .64f / 1.98f, Ease(time, GripTime, ReleaseTime)) : 1f;
            Quaternion carried = liftRotation * Quaternion.Inverse(reachRotation) *
                Quaternion.Inverse(view.rotation) * source.Rotation;

            var landing = good ? hunt.basket.TransformPoint(Slot(pickup.BasketSlot)) :
                view.TransformPoint(new Vector3(0, -.055f, .025f));
            var landingRotation = good ? hunt.basket.rotation * SlotRotation(pickup.BasketSlot) : view.rotation * carried;
            Vector3 drop = good ? landing + hunt.basket.up * DropHeight : view.TransformPoint(new Vector3(.12f, -.13f, .94f));
            Vector3 over = view.InverseTransformPoint(drop + landingRotation * holdOffset * size);
            Quaternion placeRotation = Aim(over - new Vector3(.20f, -.44f, .18f));

            Vector3 socket;
            Quaternion rotation;
            if (time < GripTime)
            {
                float reach = Ease(time, 0, GripTime - .09f);
                socket = Vector3.Lerp(grabberStart.position + grabberStart.rotation * JawSocket, contact, reach);
                rotation = Quaternion.Slerp(grabberStart.rotation, reachRotation, reach);
            }
            else if (time < LiftTime)
            {
                float lift = Ease(time, GripTime, LiftTime);
                socket = Vector3.Lerp(contact, lifted, lift);
                socket += Vector3.up * (.11f * Mathf.Sin(lift * Mathf.PI));
                rotation = Quaternion.Slerp(reachRotation, liftRotation, lift);
            }
            else if (time < ReleaseTime)
            {
                float carry = Ease(time, LiftTime, ReleaseTime);
                socket = Vector3.Lerp(lifted, over, carry);
                socket += Vector3.up * (.075f * Mathf.Sin(carry * Mathf.PI));
                rotation = Quaternion.Slerp(liftRotation, placeRotation, carry);
            }
            else
            {
                float withdraw = Ease(time, ReleaseTime, EndTime);
                socket = Vector3.Lerp(over, atRest, withdraw);
                socket += Vector3.up * (.14f * Mathf.Sin(withdraw * Mathf.PI));
                rotation = Quaternion.Slerp(placeRotation, grabberRotation, withdraw);
            }
            hunt.grabber.SetLocalPositionAndRotation(socket - rotation * JawSocket, rotation);
            float close = Ease(time, GripTime - .09f, GripTime) * (1 - Ease(time, ReleaseTime - .065f, ReleaseTime));
            SetJaws(close);

            if (time < GripTime || time >= LandTime)
            {
                ClearPayload();
                return;
            }

            EnsurePayload(target, pickup.Target);
            Payload.localScale = target.VisualRoot.lossyScale * size;
            if (time < ReleaseTime)
            {
                Quaternion relative = rotation * Quaternion.Inverse(reachRotation);
                Quaternion held = view.rotation * relative * Quaternion.Inverse(view.rotation) * source.Rotation;
                held = Quaternion.Slerp(held, landingRotation, Ease(time, LiftTime, ReleaseTime));
                if (good)
                {
                    float wriggle = Mathf.Sin((time - GripTime) * 32f) * 8f *
                        (1 - Ease(time, LiftTime, ReleaseTime));
                    held *= Quaternion.Euler(0, wriggle * .45f, wriggle);
                }
                Payload.SetPositionAndRotation(view.TransformPoint(socket) - held * holdOffset * size, held);
            }
            else
            {
                float fall = Mathf.Clamp01((time - ReleaseTime) / (LandTime - ReleaseTime));
                Quaternion spin = good ? landingRotation :
                    Quaternion.AngleAxis(150 * fall, view.right + view.up) * landingRotation;
                Payload.SetPositionAndRotation(Vector3.Lerp(drop, landing, fall * fall), spin);
            }
        }

        internal void ClearPayload()
        {
            if (!Payload) return;
            Payload.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(Payload.gameObject);
            else Object.DestroyImmediate(Payload.gameObject);
            Payload = null;
            visualTarget = 0;
        }

        void EnsurePayload(FactoryRatTarget target, int index)
        {
            if (Payload && index == visualTarget) return;
            ClearPayload();
            visualTarget = index;
            Payload = new GameObject("Grabbed " + target.name).transform;
            foreach (Transform child in target.VisualRoot)
                Object.Instantiate(child.gameObject, Payload, false);
            foreach (var renderer in Payload.GetComponentsInChildren<Renderer>(true))
            {
                renderer.renderingLayerMask |= 1;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.allowOcclusionWhenDynamic = false;
                renderer.gameObject.layer = CardboardMarkerHand.HandLayer;
            }
        }

        void SetJaws(float close)
        {
            // Separate hinges on the imported mesh converge at the grab socket.
            hunt.leftJaw.localRotation = leftRest * Quaternion.Euler(0, 14f * close, 0);
            hunt.rightJaw.localRotation = rightRest * Quaternion.Euler(0, -14f * close, 0);
        }

        static Vector3 Anchor(FactoryRatFood food) => food switch
        {
            FactoryRatFood.LiveRat => new Vector3(0, .115f, .025f),
            FactoryRatFood.RottenRat => new Vector3(-.073f, .02f, .025f),
            _ => Vector3.up * .05f
        };

        static Vector3 Slot(int index) => new Vector3(Lanes[index % 5] * .056f,
            -.088f + .061f * (index / 5), (index % 2 == 0 ? .034f : -.025f));

        static Quaternion SlotRotation(int index) => Quaternion.Euler(0,
            (index % 2) * 180 + Lanes[index % 5] * 5, 0);

        static Quaternion Aim(Vector3 direction) => Quaternion.Euler(0f, -18f, 0f) *
            Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Inverse(Shaft);
        static float Ease(float value, float start, float end) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, value));
    }
}
