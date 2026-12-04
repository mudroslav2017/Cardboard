using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Cardboard
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(BoxCollider), typeof(FactoryInteractable))]
    public sealed class FactoryGearLauncher : MonoBehaviour
    {
        enum FeedStage { Feeding, Ready, Launching }

        public const int Capacity = 10;
        const float ShotInterval = 1f / 5f;
        const float LaunchDuration = ShotInterval * .31f;
        const float FeedDuration = ShotInterval - LaunchDuration;
        const float FeedSpin = 135f;
        const float ReloadDuration = 1.06f;
        const float GripFollowRate = 13f;
        const float MaxGripLag = .17f;
        const float MaxGripTurnLag = 15f;
        const float KickPerShot = .155f;
        const float MaxKickback = .27f;
        static readonly Vector3 CarryOffset = new Vector3(.35f, -.34f, 1.04f);

        [SerializeField] Transform housing, magazine, feedGear, magazineFeed, breech, muzzle;
        [SerializeField] GameObject[] loadedGears;
        [SerializeField] Mesh roundMesh;
        [SerializeField, FormerlySerializedAs("face")] Material blockout;
        [SerializeField, FormerlySerializedAs("electricity")] Material trailMaterial;
        [SerializeField] ParticleSystem[] shavings = System.Array.Empty<ParticleSystem>();
        [SerializeField] Texture2D vignette;

        readonly HashSet<FactoryGearRound> roundsInFlight = new HashSet<FactoryGearRound>();
        readonly HashSet<CardboardDrawingSurface> cutSheets = new HashSet<CardboardDrawingSurface>();
        Rigidbody body;
        BoxCollider hitbox;
        Pose home, magazineHome;
        FactoryPickupMotion pickup;
        bool held, reloading, wasCoop;
        FeedStage feedStage;
        float reloadAge, feedAge, recoilAge = 1f, kickback;
        Vector3 walkOffset, walkTilt;
        int ammunition = Capacity;

        internal int Ammunition => ammunition;
        internal bool Reloading => reloading;
        internal string Prompt => reloading ? "RELOADING" :
            ammunition > 0 ? $"LMB - FIRE · R - RELOAD · {ammunition}/{Capacity}" : $"R - RELOAD · 0/{Capacity}";
        float Recoil => Mathf.Exp(-recoilAge * 25f);
        internal Vector3 CameraShake => new Vector3(-3.3f - Mathf.Sin(recoilAge * 90f) * .95f,
            Mathf.Cos(recoilAge * 103f) * .95f, Mathf.Sin(recoilAge * 89f) * .87f) * Recoil;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            hitbox = GetComponent<BoxCollider>();
            home = new Pose(transform.position, transform.rotation);
            magazineHome = new Pose(magazine.localPosition, magazine.localRotation);
            RefreshMagazine(ammunition);
        }

        void Update()
        {
            var game = CardboardFactoryGame.Instance;
            if (!game || wasCoop == game.MultiplayerPrototype) return;
            wasCoop = game.MultiplayerPrototype;
            if (wasCoop) EndGrip();
            housing.gameObject.SetActive(!wasCoop);
            hitbox.enabled = !wasCoop;
            if (wasCoop)
            {
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
            }
            else
            {
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
        }

        internal void BeginGrip()
        {
            pickup.Begin(transform);
            held = true;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        internal void EndGrip()
        {
            if (!held) return;
            held = reloading = false;
            pickup = default;
            recoilAge = 1f;
            kickback = 0f;
            ResetVisuals();
            body.isKinematic = false;
            body.detectCollisions = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        internal void ResetLauncher()
        {
            EndGrip();
            ammunition = Capacity;
            ResetVisuals();
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = home.position;
            body.rotation = home.rotation;
            transform.SetPositionAndRotation(home.position, home.rotation);
            foreach (var round in roundsInFlight)
            {
                if (!round) continue;
                round.gameObject.SetActive(false);
                Destroy(round.gameObject);
            }
            roundsInFlight.Clear();
            foreach (var surface in cutSheets)
                if (surface) surface.RepairGearHoles();
            cutSheets.Clear();
        }

        void ResetVisuals()
        {
            housing.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            walkOffset = walkTilt = Vector3.zero;
            magazine.SetLocalPositionAndRotation(magazineHome.position, magazineHome.rotation);
            ResetFeed();
            RefreshMagazine(ammunition);
            foreach (var system in shavings ?? System.Array.Empty<ParticleSystem>())
                if (system) system.Clear(false);
        }

        void ResetFeed()
        {
            feedStage = FeedStage.Feeding;
            feedAge = 0f;
            feedGear.gameObject.SetActive(false);
        }

        internal void TickHeld(Transform lens, float dt, bool fire, bool reload)
        {
            if (!held || dt <= 0f) return;
            Vector3 position = lens.TransformPoint(CarryOffset);
            Quaternion rotation = lens.rotation;
            bool pickingUp = pickup.Active;
            Pose pose;
            if (pickingUp) pose = pickup.Advance(position, rotation, dt);
            else
            {
                float follow = 1f - Mathf.Exp(-GripFollowRate * dt);
                Vector3 lag = Vector3.Lerp(transform.position, position, follow) - position;
                Quaternion turn = Quaternion.Slerp(transform.rotation, rotation, follow);
                pose = new Pose(position + Vector3.ClampMagnitude(lag, MaxGripLag),
                    Quaternion.RotateTowards(rotation, turn, MaxGripTurnLag));
            }
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.position = pose.position;
            body.rotation = pose.rotation;
            if (pickingUp)
            {
                AdvanceFeed(dt, false);
                return;
            }

            UpdateWalkingPose(lens);
            if (reload && !reloading && ammunition < Capacity)
            {
                reloading = true;
                reloadAge = 0f;
                ResetFeed();
            }

            if (reloading)
            {
                RecoverRecoil(dt);
                AdvanceMagazine(dt);
            }
            else AdvanceFeed(dt, fire);
        }

        void UpdateWalkingPose(Transform lens)
        {
            Vector3 step = lens.TryGetComponent(out CardboardCamera camera) ? camera.WalkingOffset : Vector3.zero;
            float side = Mathf.Clamp(step.x, -.016f, .016f);
            float rise = Mathf.Clamp(step.y, -.024f, .024f);
            walkOffset = new Vector3(side * 1.6f, rise * 2.8f, 0f);
            walkTilt = new Vector3(-rise * 145f, 0f, side * 130f);
        }

        void RecoverRecoil(float dt)
        {
            recoilAge = Mathf.Min(recoilAge + dt, 1f);
            kickback *= Mathf.Exp(-dt * 13f);
            PoseHousing();
        }

        void PoseHousing()
        {
            housing.SetLocalPositionAndRotation(walkOffset + Vector3.back * kickback,
                Quaternion.Euler(walkTilt + CameraShake * 1.45f));
        }

        void AdvanceFeed(float dt, bool fire)
        {
            // Feeding runs on its own. Only launch consumes trigger input.
            while (ammunition > 0)
            {
                if (feedStage == FeedStage.Ready)
                {
                    if (!fire || dt <= 0f) break;
                    feedStage = FeedStage.Launching;
                }

                float duration = feedStage == FeedStage.Feeding ? FeedDuration : LaunchDuration;
                float untilDone = duration - feedAge;
                if (dt < untilDone)
                {
                    feedAge += dt;
                    break;
                }

                RecoverRecoil(untilDone);
                dt -= untilDone;
                feedAge = 0f;
                if (feedStage == FeedStage.Feeding) feedStage = FeedStage.Ready;
                else
                {
                    Fire();
                    feedStage = FeedStage.Feeding;
                }
            }
            RecoverRecoil(dt);
            PoseFeed();
        }

        void PoseFeed()
        {
            if (ammunition == 0)
            {
                feedGear.gameObject.SetActive(false);
                return;
            }
            feedGear.gameObject.SetActive(true);
            float transfer = feedStage == FeedStage.Feeding ? Mathf.SmoothStep(0f, 1f, feedAge / FeedDuration) : 1f;
            float launch = feedStage == FeedStage.Launching ? feedAge / LaunchDuration : 0f;
            var seat = Vector3.Lerp(magazineFeed.position, breech.position, transfer);
            feedGear.position = Vector3.Lerp(seat, muzzle.position, launch * launch);
            feedGear.rotation = Quaternion.Slerp(magazineFeed.rotation, breech.rotation, transfer) *
                Quaternion.AngleAxis(FeedSpin * launch, Vector3.forward);
        }

        void AdvanceMagazine(float dt)
        {
            reloadAge += dt;
            float phase = Mathf.Clamp01(reloadAge / ReloadDuration);
            float extension = phase < .47f
                ? Mathf.SmoothStep(0f, 1f, phase / .34f)
                : 1f - Mathf.SmoothStep(0f, 1f, (phase - .52f) / .48f);
            magazine.SetLocalPositionAndRotation(magazineHome.position + new Vector3(-.35f, -.27f, -.08f) * extension,
                magazineHome.rotation * Quaternion.Euler(12f * extension, 19f * extension, 33f * extension));
            if (phase > .48f) RefreshMagazine(Capacity);
            if (phase < 1f) return;
            ammunition = Capacity;
            reloading = false;
        }

        void RefreshMagazine(int count)
        {
            int visible = Mathf.CeilToInt(loadedGears.Length * count / (float)Capacity);
            for (int i = 0; i < loadedGears.Length; i++) loadedGears[i].SetActive(i < visible);
        }

        void Fire()
        {
            ammunition--;
            RefreshMagazine(ammunition);
            var round = FactoryGearRound.Launch(this, muzzle.position, muzzle.rotation, FeedSpin, roundMesh, blockout, trailMaterial);
            roundsInFlight.Add(round);
            EmitSawdust(muzzle.position, muzzle.forward);
            recoilAge = 0f;
            kickback = Mathf.Min(MaxKickback, kickback + KickPerShot);
            PoseHousing();
        }

        internal void EmitSawdust(Vector3 point, Vector3 direction, bool surfaceHit = false)
        {
            if (!housing.gameObject.activeInHierarchy) return;
            var emitters = ResolveShavings();
            Vector3 origin = point + direction * .035f;
            int count = surfaceHit ? 32 : 24;
            float impactScale = surfaceHit
                ? Mathf.Lerp(1f, 3f, Mathf.InverseLerp(7f, 23f, Vector3.Distance(transform.position, point)))
                : 1f;
            for (int variant = 0; variant < emitters.Length; variant++)
            {
                var system = emitters[variant];
                if (!system || !system.gameObject.activeInHierarchy) continue;
                if (!system.isPlaying) system.Play(false);
                for (int i = variant; i < count; i += emitters.Length)
                {
                    Vector3 scatter = Random.insideUnitSphere;
                    Vector3 spread = surfaceHit ? Vector3.ProjectOnPlane(scatter, direction) : scatter;
                    Vector3 velocity = surfaceHit
                        ? direction * Random.Range(1.7f, 3.8f) + spread * 3.4f + Vector3.up * .68f
                        : direction * Random.Range(2f, 6f) + spread * 1.8f + Vector3.up * .32f;
                    system.Emit(new ParticleSystem.EmitParams
                    {
                        position = origin + spread * (surfaceHit ? .055f : .040f),
                        velocity = velocity,
                        startSize = surfaceHit ? Random.Range(.09f, .17f) * impactScale : Random.Range(.04f, .085f),
                        rotation3D = Random.rotationUniform.eulerAngles,
                        startLifetime = surfaceHit ? Random.Range(.52f, .86f) : Random.Range(.20f, .46f)
                    }, 1);
                }
            }
        }

        ParticleSystem[] ResolveShavings()
        {
            foreach (var system in shavings ?? System.Array.Empty<ParticleSystem>())
                if (system) return shavings;

            // Older open copies of FactoryShift can still have the single legacy emitter.
            var game = CardboardFactoryGame.Instance;
            var machining = game && game.station ? game.station.machiningEffects : null;
            var fallback = (machining ? machining.shavings : null) ?? System.Array.Empty<ParticleSystem>();
            foreach (var system in fallback)
            {
                if (!system) continue;
                var main = system.main;
                if (main.cullingMode != ParticleSystemCullingMode.AlwaysSimulate)
                    main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            }
            return fallback;
        }

        internal void MarkImpact(CardboardDrawingSurface sheet, Vector3 point)
        {
            if (sheet.PunchGear(point)) cutSheets.Add(sheet);
        }

        internal void Forget(FactoryGearRound round) => roundsInFlight.Remove(round);

        void OnGUI()
        {
            if (!held || !vignette || recoilAge > .32f || Event.current.type != EventType.Repaint) return;
            var game = CardboardFactoryGame.Instance;
            if (!game || game.PlayerBlocked || game.CameraOverride || game.CaptureActive) return;
            var color = GUI.color;
            GUI.color = new Color(.22f, .58f, 1f, Recoil * .56f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), vignette, ScaleMode.StretchToFill);
            GUI.color = color;
        }
    }
}
