using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(FactoryInteractable))]
    public sealed class FactoryWaterTool : MonoBehaviour
    {
        public enum Kind { Bucket, Dryer }

        [SerializeField] Kind kind;
        [SerializeField] Transform outlet, fillSurface;
        [SerializeField] ParticleSystem spray, splashes;
        [SerializeField] AudioSource motor;

        const float PourTime = 1.22f;
        const float PourSpeed = 8.4f;
        const float JetRange = 4.7f;
        const int WorldMask = Physics.DefaultRaycastLayers & ~((1 << 10) | (1 << 9));
        static AudioClip dryerLoop;

        struct WaterDrop
        {
            public Vector3 position, velocity;
            public float remaining;
        }

        readonly List<WaterDrop> drops = new List<WaterDrop>();
        readonly RaycastHit[] hits = new RaycastHit[40];
        readonly Collider[] nearby = new Collider[96];
        readonly HashSet<Rigidbody> blownBodies = new HashSet<Rigidbody>();
        readonly HashSet<FactorySoakedCardboard> blownPeople = new HashSet<FactorySoakedCardboard>();
        Rigidbody body;
        Transform lens;
        CardboardRunner owner;
        FactoryInteractable pickup;
        Vector3 home, fillTop;
        Quaternion homeRotation;
        float water = 1f, tilt, nextDrop, nextAir;
        bool pouring, blowing;
        FactoryPickupMotion pickupMotion;

        internal bool CanRefill => kind == Kind.Bucket && water <= 0f && lens &&
            Vector3.SqrMagnitude(lens.position - home) < 3.2f;
        internal string Prompt => kind == Kind.Dryer ? "HOLD LMB - DRY  /  RMB - PUT DOWN" :
            CanRefill ? "E - REFILL BUCKET  /  RMB - PUT DOWN" :
            water > 0f ? "LMB - POUR  /  RMB - PUT DOWN" : "EMPTY BUCKET  /  RMB - PUT DOWN";

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            pickup = GetComponent<FactoryInteractable>();
            home = transform.position;
            homeRotation = transform.rotation;
            if (fillSurface) fillTop = fillSurface.localPosition;
            if (motor)
            {
                if (!dryerLoop) dryerLoop = CreateMotorLoop();
                motor.clip = dryerLoop;
            }
        }

        internal void BeginGrip(Transform view, CardboardRunner player)
        {
            lens = view;
            owner = player;
            tilt = 0f;
            pickupMotion.Begin(transform);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        internal void ReadTrigger(bool pressed, bool down)
        {
            if (kind == Kind.Bucket)
            {
                if (pressed && water > 0f && !pouring)
                {
                    if (drops.Count == 0) owner = CardboardRunner.Player;
                    pouring = true;
                    nextDrop = 0f;
                }
            }
            else if (down != blowing)
            {
                blowing = down;
                if (motor)
                {
                    if (!blowing) motor.Stop();
                    else if (!pickupMotion.Active) motor.Play();
                }
            }
        }

        internal void TickGrip(float dt)
        {
            float target = kind == Kind.Bucket && pouring && !pickupMotion.Active ? 1f : 0f;
            tilt = Mathf.MoveTowards(tilt, target, dt * (target > 0f ? 3.6f : 2.8f));
            bool arriving = pickupMotion.Active;
            Pose(dt);
            if (arriving && !pickupMotion.Active && blowing && motor) motor.Play();
        }

        void Pose(float dt)
        {
            Vector3 offset = kind == Kind.Bucket ? new Vector3(.20f, -.34f, .85f) : new Vector3(.26f, -.24f, .70f);
            Quaternion rotation = kind == Kind.Bucket
                ? lens.rotation * Quaternion.Euler(Mathf.SmoothStep(0f, 1f, tilt) * 104f, 0f, 0f)
                : lens.rotation;
            Vector3 position = lens.TransformPoint(offset);
            var pose = pickupMotion.Advance(position, rotation, dt);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.position = pose.position;
            body.rotation = pose.rotation;
        }

        internal void EndGrip()
        {
            if (!lens) return;
            lens = null;
            pouring = blowing = false;
            pickupMotion = default;
            if (motor) motor.Stop();
            body.isKinematic = false;
            body.detectCollisions = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = Vector3.zero;
        }

        internal void Refill()
        {
            water = 1f;
            UpdateWaterLevel();
        }

        internal void ResetTool()
        {
            EndGrip();
            drops.Clear();
            if (spray) spray.Clear();
            if (splashes) splashes.Clear();
            tilt = 0f;
            if (kind == Kind.Bucket) Refill();
            transform.SetPositionAndRotation(home, homeRotation);
            body.position = home;
            body.rotation = homeRotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        void FixedUpdate()
        {
            var game = CardboardFactoryGame.Instance;
            if (!game || game.MultiplayerPrototype || game.PlayerBlocked || game.CaptureActive || game.CameraOverride)
                return;
            float dt = Time.fixedDeltaTime;
            if (kind == Kind.Dryer)
            {
                if (lens && blowing && !pickupMotion.Active) Blow(dt);
                return;
            }
            if (lens && pouring && !pickupMotion.Active && tilt > .65f)
            {
                water = Mathf.MoveTowards(water, 0f, dt / PourTime);
                nextDrop -= dt;
                if (nextDrop <= 0f)
                {
                    EmitWater();
                    nextDrop += .042f;
                }
                UpdateWaterLevel();
                if (water <= 0f) pouring = false;
            }
            StepDrops(dt);
        }

        void UpdateWaterLevel()
        {
            if (fillSurface)
            {
                fillSurface.gameObject.SetActive(water > .01f);
                fillSurface.localPosition = fillTop - Vector3.up * (.25f * (1f - water));
            }
            pickup.prompt = water > 0f ? "E - TAKE WATER BUCKET" : "E - TAKE EMPTY BUCKET";
        }

        void EmitWater()
        {
            Vector3 direction = (lens.forward + lens.up * .18f).normalized;
            Vector3 velocity = direction * PourSpeed + lens.right * Random.Range(-.70f, .70f);
            Vector3 position = outlet.position + direction * .035f;
            drops.Add(new WaterDrop { position = position, velocity = velocity, remaining = 1.6f });
            for (int i = 0; i < 4; i++)
            {
                Emit(spray, position + Random.insideUnitSphere * .052f,
                    velocity + Random.insideUnitSphere * .61f,
                    Random.Range(.048f, .10f), .80f);
            }
        }

        void StepDrops(float dt)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var drop = drops[i];
                Vector3 travel = (drop.velocity + Physics.gravity * (.5f * dt)) * dt;
                int count = Physics.SphereCastNonAlloc(drop.position, .064f, travel.normalized, hits,
                    travel.magnitude, WorldMask, QueryTriggerInteraction.Ignore);
                if (NearestHit(count, owner ? owner.transform : null, out var hit))
                {
                    WetHit(hit, travel.normalized);
                    drops.RemoveAt(i);
                    continue;
                }
                drop.position += travel;
                drop.velocity += Physics.gravity * dt;
                drop.remaining -= dt;
                if (drop.remaining <= 0f) drops.RemoveAt(i);
                else drops[i] = drop;
            }
        }

        void WetHit(RaycastHit hit, Vector3 velocity)
        {
            if (hit.collider.GetComponentInParent<FactorySoakedCardboard>() is { } direct)
            {
                direct.Soak(hit.point, velocity, .34f);
            }
            else
            {
                int count = Physics.OverlapSphereNonAlloc(hit.point, .46f, nearby, WorldMask, QueryTriggerInteraction.Ignore);
                blownPeople.Clear();
                for (int i = 0; i < count; i++)
                {
                    var sheet = nearby[i].GetComponentInParent<FactorySoakedCardboard>();
                    if (sheet && blownPeople.Add(sheet)) sheet.Soak(hit.point, velocity, .09f);
                }
            }
            for (int i = 0; i < 5; i++)
                Emit(splashes, hit.point + hit.normal * .025f, hit.normal * 1.3f + Random.insideUnitSphere * 1.65f,
                    Random.Range(.027f, .056f), .29f);
        }

        void Blow(float dt)
        {
            Vector3 forward = outlet.forward;
            Vector3 origin = outlet.position + forward * .065f;
            if (owner && Vector3.Dot(lens.forward, Vector3.down) > .67f &&
                owner.TryGetComponent(out FactorySoakedCardboard self))
                self.Dry(dt * .48f);

            nextAir -= dt;
            if (nextAir <= 0f)
            {
                Vector3 jitter = Random.insideUnitSphere;
                Emit(spray, origin + jitter * .035f, forward * 7.8f + jitter * 1.25f, .038f, .32f);
                nextAir += .029f;
            }

            blownBodies.Clear();
            blownPeople.Clear();
            int count = Physics.OverlapSphereNonAlloc(origin + forward * (JetRange * .5f), JetRange * .56f,
                nearby, WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = nearby[i];
                var sheet = collider.GetComponentInParent<FactorySoakedCardboard>();
                var target = collider.attachedRigidbody;
                if ((sheet && (sheet.transform == owner?.transform || blownPeople.Contains(sheet))) ||
                    (!sheet && (!target || target.isKinematic || target == body || blownBodies.Contains(target)))) continue;

                Vector3 point = collider.bounds.center;
                Vector3 direction = point - origin;
                float distance = direction.magnitude;
                if (distance > JetRange || distance < .04f) continue;
                direction /= distance;
                float aim = Vector3.Dot(direction, forward);
                if (aim < .83f) continue;

                // Walls and other objects interrupt the jet before it reaches the target.
                int blockers = Physics.RaycastNonAlloc(origin, direction, hits, distance, WorldMask, QueryTriggerInteraction.Ignore);
                if (NearestHit(blockers, owner ? owner.transform : null, out var hit) &&
                    (sheet ? hit.collider.GetComponentInParent<FactorySoakedCardboard>() != sheet : hit.rigidbody != target))
                    continue;

                float strength = Mathf.InverseLerp(.83f, .98f, aim) * Mathf.Lerp(1f, .23f, distance / JetRange);
                if (sheet)
                {
                    blownPeople.Add(sheet);
                    sheet.Dry(dt * .83f * strength);
                    sheet.Push(direction, strength, dt);
                }
                else
                {
                    blownBodies.Add(target);
                    if (target.TryGetComponent(out FactoryPaperPlane plane))
                    {
                        plane.ReceiveAirflow(forward, strength);
                        continue;
                    }
                    float massFactor = Mathf.Clamp(Mathf.Sqrt(1.3f / target.mass), .075f, 1.8f);
                    if (Vector3.Dot(target.linearVelocity, direction) < 8f)
                        target.AddForceAtPosition((direction + Vector3.up * .21f) * (18f * massFactor * strength),
                            point, ForceMode.Acceleration);
                }
            }
        }

        bool NearestHit(int count, Transform ignored, out RaycastHit hit)
        {
            hit = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var candidate = hits[i];
                if (candidate.distance >= nearest || candidate.collider.transform.IsChildOf(transform) ||
                    (ignored && candidate.collider.transform.IsChildOf(ignored))) continue;
                hit = candidate;
                nearest = candidate.distance;
            }
            return nearest < float.PositiveInfinity;
        }

        static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float life)
        {
            if (!system) return;
            if (!system.isPlaying) system.Play(false);
            system.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startLifetime = life
            }, 1);
        }

        static AudioClip CreateMotorLoop()
        {
            const int rate = 22050;
            var samples = new float[rate];
            var random = new System.Random(843);
            float noise = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                noise = Mathf.Lerp(noise, (float)random.NextDouble() * 2f - 1f, .27f);
                float turns = 2f * Mathf.PI * i / rate;
                samples[i] = noise * .32f + Mathf.Sin(turns * 228f) * .063f + Mathf.Sin(turns * 456f) * .024f;
            }
            var clip = AudioClip.Create("Cordless dryer airflow loop", rate, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
