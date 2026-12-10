using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardboard
{
    public sealed class FactoryForklift : MonoBehaviour
    {
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] Rigidbody body;
        [SerializeField] BoxCollider floor;
        [SerializeField] Transform carriage, seat, exit, parking;
        [SerializeField] Transform steeringWheel;
        [SerializeField] Transform[] frontSteering, wheelDrums;
        [SerializeField, Min(.01f)] float wheelRadius = .34f;

        const float LowestFork = .088f;
        const float HighestFork = 2.55f;
        const float ForkMidpoint = (LowestFork + HighestFork) * .5f;
        const float LiftSpeed = 1.25f;
        const float MaxLiftError = .12f;
        const float LiftSpring = 30000f;
        const float LiftDamping = 1800f;
        const float MaxRaiseForce = 5500f;
        const float ContactRadius = .16f;
        const float VehicleMass = 220f;
        const float TireGrip = 5f;
        const float SideClearance = .68f;

        CardboardRunner driver;
        bool waitForInteractRelease;
        Rigidbody carriageBody;
        ConfigurableJoint liftJoint;
        float forkTarget;
        Vector2 driveInput;
        float frontAxle, rearAxle;
        float hoistInput, steering;
        float[] wheelAngles;
        Quaternion steeringWheelRest;

        internal bool Driving => driver;

        void Awake()
        {
            body.mass = VehicleMass;
            body.isKinematic = false;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = .12f;
            body.angularDamping = .45f;
            body.centerOfMass = Vector3.up * .44f;
            body.solverIterations = 16;
            body.solverVelocityIterations = 8;

            if (steeringWheel) steeringWheelRest = steeringWheel.localRotation;
            wheelAngles = new float[wheelDrums.Length];
            foreach (var wheel in wheelDrums)
            {
                float axle = transform.InverseTransformPoint(wheel.position).z;
                if (axle > 0f) frontAxle = axle;
                else rearAxle = axle;
            }
            body.ResetInertiaTensor();
            var inertia = body.inertiaTensor;
            body.inertiaTensorRotation = Quaternion.identity;
            body.inertiaTensor = inertia;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            carriageBody = carriage.GetComponent<Rigidbody>();
            liftJoint = carriage.GetComponent<ConfigurableJoint>();
            if (!carriageBody || !liftJoint) ConfigureLiftMechanism();
            carriageBody.useGravity = true;
            liftJoint.yDrive = default;
            forkTarget = LowestFork;
        }

#if UNITY_EDITOR
        public void BakeSceneObjects()
        {
            ConfigureLiftMechanism();
            if (GetComponents<SphereCollider>().Length == wheelDrums.Length) return;
            var tireMaterial = new PhysicsMaterial("Forklift tire contact")
            {
                // Traction is applied at the axles so steering does not fight static contact friction.
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            foreach (var wheel in wheelDrums)
            {
                Vector3 hub = transform.InverseTransformPoint(wheel.position);
                var contact = gameObject.AddComponent<SphereCollider>();
                contact.center = new Vector3(hub.x, ContactRadius, hub.z);
                contact.radius = ContactRadius;
                contact.sharedMaterial = tireMaterial;
            }
        }
#endif

        void ConfigureLiftMechanism()
        {
            if (!carriage.TryGetComponent(out carriageBody)) carriageBody = carriage.gameObject.AddComponent<Rigidbody>();
            carriageBody.mass = 32f;
            carriageBody.useGravity = true;
            carriageBody.interpolation = RigidbodyInterpolation.Interpolate;
            carriageBody.collisionDetectionMode = carriage.GetComponentInChildren<MeshCollider>()
                ? CollisionDetectionMode.ContinuousSpeculative
                : CollisionDetectionMode.ContinuousDynamic;
            carriageBody.solverIterations = 18;
            carriageBody.solverVelocityIterations = 8;

            if (!carriage.TryGetComponent(out liftJoint)) liftJoint = carriage.gameObject.AddComponent<ConfigurableJoint>();
            liftJoint.autoConfigureConnectedAnchor = false;
            liftJoint.connectedBody = body;
            liftJoint.anchor = Vector3.zero;
            var anchor = carriage.localPosition;
            anchor.y = ForkMidpoint;
            liftJoint.connectedAnchor = anchor;
            liftJoint.xMotion = liftJoint.zMotion = ConfigurableJointMotion.Locked;
            liftJoint.yMotion = ConfigurableJointMotion.Limited;
            liftJoint.angularXMotion = liftJoint.angularYMotion = liftJoint.angularZMotion = ConfigurableJointMotion.Locked;
            liftJoint.linearLimit = new SoftJointLimit { limit = ForkMidpoint - LowestFork };
            liftJoint.yDrive = default;
            liftJoint.enableCollision = false;
        }

        internal bool TryGetDriverView(Transform player, out Vector3 position, out float yaw)
        {
            position = seat.TransformPoint(new Vector3(0f, 1.75f, .38f));
            yaw = transform.eulerAngles.y;
            return driver && driver.transform == player;
        }

        internal bool Enter(CardboardRunner player)
        {
            if (!player || driver) return false;
            driver = player;
            waitForInteractRelease = true;
            driver.PlaceAtWorkAnchor(seat.position, false);
            var view = player == CardboardRunner.Player && Camera.main ? Camera.main.GetComponent<CardboardCamera>() : null;
            if (view)
            {
                view.transform.rotation = Quaternion.LookRotation(transform.forward - Vector3.up * .16f);
                view.AdoptCurrentView();
            }
            return true;
        }

        internal void LeaveSeat() => Dismount(exit.position);

        void Dismount(Vector3 point)
        {
            if (!driver) return;
            driver.PlaceAtWorkAnchor(point, true);
            driver = null;
            driveInput = Vector2.zero;
            hoistInput = 0f;
        }

        internal void ResetVehicle()
        {
            LeaveSeat();
            var carriageOffset = liftJoint.connectedAnchor;
            carriageOffset.y = LowestFork;
            var chassisPosition = parking.position;
            var chassisRotation = parking.rotation;
            body.position = chassisPosition;
            body.rotation = chassisRotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            carriageBody.position = chassisPosition + chassisRotation * carriageOffset;
            carriageBody.rotation = chassisRotation;
            carriageBody.linearVelocity = Vector3.zero;
            carriageBody.angularVelocity = Vector3.zero;
            hoistInput = 0f;
            forkTarget = LowestFork;
            steering = 0f;
            System.Array.Clear(wheelAngles, 0, wheelAngles.Length);
            PoseWheels(0f);
        }

        void Update()
        {
            if (!Driving || game.MultiplayerPrototype) return;
            var keyboard = Keyboard.current;
            if (game.PlayerBlocked || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked || keyboard == null)
            {
                driveInput = Vector2.zero;
                hoistInput = 0f;
                return;
            }
            ReadControls(keyboard, Mouse.current);
        }

        void ReadControls(Keyboard keyboard, Mouse mouse)
        {
            bool dismount = !waitForInteractRelease && keyboard.eKey.wasPressedThisFrame;
            if (!keyboard.eKey.isPressed) waitForInteractRelease = false;
            Control(dismount,
                Axis(keyboard.aKey.isPressed, keyboard.dKey.isPressed), Axis(keyboard.sKey.isPressed, keyboard.wKey.isPressed),
                mouse == null ? 0f : Axis(mouse.leftButton.isPressed, mouse.rightButton.isPressed));
        }

        internal void Control(bool dismount, float steer, float forward, float lift)
        {
            if (dismount)
            {
                driveInput = Vector2.zero;
                hoistInput = 0f;
                Vector3 left = exit.position;
                Vector3 otherSide = exit.localPosition;
                otherSide.x = -otherSide.x;
                Vector3 right = transform.TransformPoint(otherSide);
                if (CanDismount(left)) Dismount(left);
                else if (CanDismount(right)) Dismount(right);
                return;
            }
            driveInput = new Vector2(steer, forward);
            hoistInput = lift;
        }

        internal void AddCoopParts(System.Collections.Generic.List<Transform> parts)
        {
            parts.Add(body.transform);
            parts.Add(carriage);
            parts.AddRange(frontSteering);
            parts.AddRange(wheelDrums);
        }

        static bool CanDismount(Vector3 point) => !Physics.CheckCapsule(point + Vector3.up * .34f,
            point + Vector3.up * 1.4f, .29f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        static float Axis(bool negative, bool positive) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        void FixedUpdate() => Advance(Time.fixedDeltaTime);

        void Advance(float dt)
        {
            steering = Mathf.MoveTowards(steering, driveInput.x * 34f, 145f * dt);
            Vector3 forward = body.rotation * Vector3.forward;
            float speed = Vector3.Dot(body.linearVelocity, forward);
            if (Driving || !body.IsSleeping()) ApplyTraction(forward, speed);
            PoseWheels(dt);
            DriveLift(dt);
            if (driver) driver.transform.position = body.position + body.rotation * seat.localPosition;
        }

        void ApplyTraction(Vector3 forward, float speed)
        {
            float targetSpeed = driveInput.y * (driveInput.y < 0f ? 2.4f : 3.6f);
            var bounds = floor.bounds;
            Vector3 position = body.position;
            Vector3 direction = forward * Mathf.Sign(targetSpeed);
            // Brake at the open ends of the hall without teleporting the chassis.
            Vector3 projected = position + direction * .65f;
            if ((direction.x > 0f && projected.x > bounds.max.x - SideClearance) ||
                (direction.x < 0f && projected.x < bounds.min.x + SideClearance) ||
                (direction.z > 0f && projected.z > bounds.max.z - SideClearance) ||
                (direction.z < 0f && projected.z < bounds.min.z + SideClearance))
                targetSpeed = 0f;

            float limit = Mathf.Abs(targetSpeed) > Mathf.Abs(speed) && targetSpeed * speed >= 0f ? 4.4f : 8f;
            float acceleration = Mathf.Clamp((targetSpeed - speed) * 13f, -limit, limit);
            if (Mathf.Abs(acceleration) > .015f) body.AddForce(forward * (VehicleMass * acceleration));

            Vector3 right = body.rotation * Vector3.right;
            Vector3 frontRight = Quaternion.AngleAxis(steering, Vector3.up) * right;
            ApplyAxleGrip(position + forward * frontAxle, frontRight);
            ApplyAxleGrip(position + forward * rearAxle, right);
        }

        void ApplyAxleGrip(Vector3 position, Vector3 right)
        {
            float slip = Vector3.Dot(body.GetPointVelocity(position), right);
            if (Mathf.Abs(slip) < .002f) return;
            float correction = Mathf.Clamp(slip * TireGrip, -6f, 6f);
            body.AddForceAtPosition(-right * (VehicleMass * .5f * correction), position);
        }

        void DriveLift(float dt)
        {
            Vector3 axis = body.rotation * Vector3.up;
            float height = Vector3.Dot(carriageBody.position - body.position, axis);
            // Limit how much motion can build up while a tine is blocked.
            if (hoistInput != 0f)
            {
                float target = Mathf.Clamp(forkTarget + hoistInput * LiftSpeed * dt, height - MaxLiftError, height + MaxLiftError);
                forkTarget = Mathf.Clamp(target, LowestFork, HighestFork);
            }

            float speed = Vector3.Dot(carriageBody.linearVelocity - body.linearVelocity, axis);
            float carriageWeight = -carriageBody.mass * Vector3.Dot(Physics.gravity, axis);
            float force = LiftSpring * (forkTarget - height) - LiftDamping * speed + carriageWeight;
            // The hydraulics support and raise the carriage. Gravity lowers it onto obstacles.
            force = Mathf.Clamp(force, 0f, MaxRaiseForce);
            if (force < 1f) return;
            carriageBody.AddForce(axis * force);
            body.AddForce(-axis * force);
        }

        void PoseWheels(float dt)
        {
            if (steeringWheel && !game.MultiplayerPrototype)
                steeringWheel.localRotation = steeringWheelRest * Quaternion.AngleAxis(steering * 4.4f, Vector3.up);

            float wheelbase = frontAxle - rearAxle;
            float turn = Mathf.Tan(steering * Mathf.Deg2Rad);
            foreach (var pivot in frontSteering)
            {
                float yaw = Mathf.Atan2(wheelbase * turn, wheelbase - pivot.localPosition.x * turn) * Mathf.Rad2Deg;
                pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            for (int i = 0; i < wheelDrums.Length; i++)
            {
                var wheel = wheelDrums[i];
                Vector3 hub = body.position + body.rotation * wheel.parent.localPosition;
                Vector3 forward = body.rotation * wheel.parent.localRotation * Vector3.forward;
                float speed = Vector3.Dot(body.GetPointVelocity(hub), forward);
                wheelAngles[i] = Mathf.Repeat(wheelAngles[i] + speed * dt / wheelRadius * Mathf.Rad2Deg, 360f);
                wheel.localRotation = Quaternion.Euler(wheelAngles[i], 0f, 0f);
            }
        }
    }
}
