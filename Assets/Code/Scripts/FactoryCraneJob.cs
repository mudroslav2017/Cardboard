using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardboard
{
    public sealed class FactoryCraneJob : MonoBehaviour
    {
        [Header("Factory access")]
        [SerializeField] CardboardFactoryGame game;
        [SerializeField] Transform entrance, workshopLanding, westBoundary, hallRecovery;

        [Header("Ladder, roof and cab")]
        [SerializeField] Transform ladderBottom, ladderTop, ladderExit, catwalkLanding;
        [SerializeField] FactoryCraneLadder accessLadder;
        [SerializeField] Transform hatchBottom, hatchTop, cabinLanding, roofLanding, driverStand, console;

        [Header("Rail crane")]
        [SerializeField] Transform chassis, slew, minimumRail, maximumRail, tip;
        [SerializeField] FactoryCraneCable hoistLine;
        [SerializeField] Rigidbody hook;
        [SerializeField, Min(.1f)] float railSpeed = 2.8f;
        [SerializeField, Min(.1f)] float slewSpeed = 57f;
        [SerializeField, Min(.1f)] float hoistSpeed = 1.8f;
        [SerializeField, Range(15f, 70f)] float spillAngle = 41f;

        [Header("Freight")]
        [SerializeField] FactoryCraneLoad load, assemblyLoad;
        [SerializeField] Transform loadHome, assemblyHome;
        [SerializeField] FactoryStaffedGearLine[] staffedLines = System.Array.Empty<FactoryStaffedGearLine>();
        [SerializeField] Rigidbody truck;
        [SerializeField] Transform dock, tunnel;
        [SerializeField] BoxCollider trailerZone;
        [SerializeField] FactoryCraneImpact truckDamage;
        [SerializeField] FactoryCraneWall[] breakableWalls = System.Array.Empty<FactoryCraneWall>();
        [SerializeField] FactoryForklift forklift;

        enum TruckPhase { Parked, Dispatching, Departing, Reversing }
        CardboardRunner operatorPlayer;
        CardboardCamera view;
        FactoryCraneGauge loadGauge;
        Transform climbBottom, climbTop, climbExitBelow, climbExitAbove, climbEntry;
        Vector3 hatchStart, hatchEyeOffset;
        Quaternion hatchStartRotation, hatchViewRotation;
        float hatchElapsed;
        bool enteringHatch;
        const float HatchDuration = 1.85f;
        const float OverloadHold = 1f;
        const float StaffedDefectRampSeconds = 120f;
        float staffedDefectTime;
        bool operating, releaseLoad, resetLoad, attemptedLanding, landingFault;
        FactoryCraneLoad activeLoad, releasedLoad;
        float railInput, slewInput, hoistInput, precision;
        float railVelocity, slewVelocity;
        float startRail, faultDelay, spillTime, latchTime, settleTime, recoverTime, dispatchTime;
        Quaternion startSlew;
        Vector3 carriedOnTruck;
        Vector2 loadDeflection;
        float swingRatio;
        TruckPhase truckPhase;
        int deliveries;
        bool coopReplica;
        string remoteBoardStatus, remoteBoardCount;

        public bool HatchInMotion { get; private set; }
        public bool HoldsPlayer => operating || climbBottom != null || HatchInMotion || (forklift && forklift.Driving);
        internal FactoryCraneLoad PickupPallet => CanPickUp(load) ? load : null;
        internal FactoryCraneLoad AssemblyPallet => !game.MultiplayerPrototype && CanPickUp(assemblyLoad) ? assemblyLoad : null;
        bool CarryingLoad => activeLoad && activeLoad.Attached;
        bool CanPickUp(FactoryCraneLoad pallet) => truckPhase == TruckPhase.Parked &&
            pallet && pallet.isActiveAndEnabled && pallet.Ready && !pallet.Spilled && !(attemptedLanding && pallet == activeLoad);
        internal bool IsAvailable => isActiveAndEnabled && hoistLine;

        internal bool TryGetForkliftView(Transform player, out Vector3 position, out float yaw)
        {
            if (forklift) return forklift.TryGetDriverView(player, out position, out yaw);
            position = default;
            yaw = 0f;
            return false;
        }

        public bool InHall(Vector3 point) => point.x < entrance.position.x - .42f && point.y > -2.5f;

        public bool CanWalkThrough(Vector3 point) => InHall(point) ||
            (point.x < entrance.position.x + .90f && Mathf.Abs(point.z - entrance.position.z) < 1.38f);

        public float WestLimit => westBoundary.position.x;
        public Vector3 RecoveryPoint => hallRecovery.position;

        internal float StaffedDefectProgress => staffedDefectTime / StaffedDefectRampSeconds;

        internal void ResetStaffedDefectProgress() => staffedDefectTime = 0f;

        void TickStaffedDefects(float dt)
        {
            bool working = false;
            foreach (var line in staffedLines)
            {
                if (!line || !line.isActiveAndEnabled) continue;
                if (line.RepairPending) return;
                working |= line.Working;
            }
            if (working) staffedDefectTime = Mathf.Min(staffedDefectTime + dt, StaffedDefectRampSeconds);
        }

        internal void SendProductionWorkersToLunch(System.Collections.Generic.List<CardboardRunner> workers)
        {
            foreach (var line in staffedLines)
                if (line && line.isActiveAndEnabled) line.SendOperatorsToLunch(workers);
        }

        void Awake()
        {
            if (!hoistLine) hoistLine = GetComponentInChildren<FactoryCraneCable>(true);
            if (!hoistLine)
            {
                enabled = false;
                Debug.LogWarning("The crane hoist is missing from the loaded scene. Reopen FactoryShift to load the current scene asset.", this);
                return;
            }
            startRail = chassis.localPosition.x;
            startSlew = slew.localRotation;
            foreach (var wall in breakableWalls) wall.BindToCrane(this);
        }

        public void ResetJob()
        {
            ResetStaffedDefectProgress();
            if (!IsAvailable) return;
            foreach (var line in staffedLines) line.ResetLine();
            ReturnToWorkshop(CardboardRunner.Player);
            if (forklift) forklift.ResetVehicle();
            ClearMotorCommands();
            railVelocity = slewVelocity = 0f;
            if (accessLadder) accessLadder.ResetLadder();
            Vector3 position = chassis.localPosition;
            position.x = startRail;
            chassis.localPosition = position;
            slew.localRotation = startSlew;
            truckPhase = TruckPhase.Parked;
            truck.position = dock.position;
            deliveries = 0;
            faultDelay = 0f;
            truckDamage.Restore();
            foreach (var wall in breakableWalls) wall.Restore();
            releasedLoad = null;
            ClearActiveLoad();
            RestoreLoad(load);
            if (assemblyLoad)
            {
                assemblyLoad.ClearAssembly();
                if (game.MultiplayerPrototype) assemblyLoad.gameObject.SetActive(false);
                else RestoreLoad(assemblyLoad);
            }
            hoistLine.ResetAt(tip.position, hoistLine.InitialLength);
        }

        public bool Use(CardboardRunner player, CraneAccess action)
        {
            if (!IsAvailable || !player || HoldsPlayer || player.InSewer || game.IntroActive || game.CaptureActive || game.Ended) return false;
            operatorPlayer = player;
            switch (action)
            {
                case CraneAccess.LadderBottom:
                    BeginClimb(ladderBottom, ladderTop, ladderExit, catwalkLanding, false);
                    break;
                case CraneAccess.LadderTop:
                    BeginClimb(ladderBottom, ladderTop, ladderExit, catwalkLanding, true);
                    break;
                case CraneAccess.RoofHatch:
                    BeginHatch(true);
                    break;
                case CraneAccess.CabinHatch:
                    BeginHatch(false);
                    break;
                case CraneAccess.Forklift:
                    return forklift && forklift.Enter(player);
                case CraneAccess.Console:
                    operating = true;
                    player.PlaceAtWorkAnchor(driverStand.position, false);
                    view = player == CardboardRunner.Player && Camera.main ? Camera.main.GetComponent<CardboardCamera>() : null;
                    if (view)
                    {
                        var eyes = driverStand.position + Vector3.up * 1.62f;
                        view.transform.rotation = Quaternion.LookRotation(hook.position - eyes);
                        view.AdoptCurrentView();
                    }
                    break;
            }
            return true;
        }

        void BeginClimb(Transform bottom, Transform top, Transform below, Transform above, bool fromTop)
        {
            climbBottom = bottom;
            climbTop = top;
            climbExitBelow = below;
            climbExitAbove = above;
            climbEntry = fromTop ? top : bottom;
            if (accessLadder) accessLadder.SetRolled(false);
            if (!EnterExtendedLadder()) operatorPlayer.PlaceAtWorkAnchor(operatorPlayer.transform.position, false);
        }

        bool EnterExtendedLadder()
        {
            if (accessLadder && !accessLadder.Extended) return false;
            operatorPlayer.PlaceAtWorkAnchor(climbEntry.position, false);
            climbEntry = null;
            return true;
        }

        void Climb(float step)
        {
            if (climbEntry && !EnterExtendedLadder()) return;
            if (Mathf.Abs(step) < .0001f) return;
            var bottom = climbBottom.position;
            var top = climbTop.position;
            float height = operatorPlayer.transform.position.y + step;
            operatorPlayer.transform.position = Vector3.Lerp(bottom, top, Mathf.InverseLerp(bottom.y, top.y, height));
            if (step > 0f && height >= top.y)
            {
                EndClimb(climbExitAbove.position);
                if (accessLadder) accessLadder.SetRolled(true);
            }
            else if (step < 0f && height <= bottom.y)
                EndClimb(climbExitBelow.position);
        }

        void EndClimb(Vector3 feet)
        {
            climbBottom = null;
            operatorPlayer.PlaceAtWorkAnchor(feet, true);
        }

        void BeginHatch(bool entering)
        {
            view = operatorPlayer == CardboardRunner.Player && Camera.main ? Camera.main.GetComponent<CardboardCamera>() : null;
            enteringHatch = entering;
            hatchStart = operatorPlayer.transform.position;
            hatchStartRotation = view ? view.transform.rotation : Quaternion.LookRotation(slew.forward);
            hatchViewRotation = hatchStartRotation;
            hatchEyeOffset = Vector3.zero;
            hatchElapsed = 0f;
            HatchInMotion = true;
            operatorPlayer.PlaceAtWorkAnchor(hatchStart, false);
        }

        void AnimateHatch(float dt)
        {
            hatchElapsed = Mathf.Min(HatchDuration, hatchElapsed + dt);
            float t = hatchElapsed / HatchDuration;
            Vector3 entry = (enteringHatch ? hatchTop : hatchBottom).position;
            Vector3 endOfLadder = (enteringHatch ? hatchBottom : hatchTop).position;
            Vector3 landing = (enteringHatch ? cabinLanding : roofLanding).position;
            float stepOn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .25f, t));
            float climb = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, .77f, t));
            float stepOff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.77f, 1f, t));
            var feet = Vector3.Lerp(Vector3.Lerp(hatchStart, entry, stepOn), endOfLadder, climb);
            operatorPlayer.transform.position = Vector3.Lerp(feet, landing, stepOff);

            float grip = Mathf.Sin(Mathf.PI * t);
            float rung = Mathf.Sin(climb * 8f * Mathf.PI);
            hatchEyeOffset = hatchTop.right * (.035f * grip * rung) + Vector3.up * (grip * (-.18f + .04f * rung));
            var towardsLadder = Quaternion.LookRotation(-hatchTop.forward + Vector3.up * (enteringHatch ? -.48f : .24f));
            var exitFacing = enteringHatch && console ? console.position - landing - Vector3.up * 1.62f :
                enteringHatch ? slew.forward : Vector3.ProjectOnPlane(landing - endOfLadder, Vector3.up);
            var towardsExit = Quaternion.LookRotation(exitFacing);
            hatchViewRotation = Quaternion.Slerp(Quaternion.Slerp(hatchStartRotation, towardsLadder, stepOn), towardsExit, stepOff)
                * Quaternion.Euler(0f, 0f, 2.2f * grip * rung);

            if (t < 1f) return;
            HatchInMotion = false;
            operatorPlayer.PlaceAtWorkAnchor(landing, true);
            if (view)
            {
                view.transform.rotation = towardsExit;
                view.AdoptCurrentView();
            }
        }

        internal bool TryGetHatchView(out Vector3 position, out Quaternion rotation)
        {
            position = HatchInMotion ? operatorPlayer.transform.position + Vector3.up * 1.62f + hatchEyeOffset : default;
            rotation = hatchViewRotation;
            return HatchInMotion;
        }

        void LeaveControls()
        {
            operating = false;
            ClearMotorCommands();
            railVelocity = slewVelocity = 0f;
            operatorPlayer.PlaceAtWorkAnchor(driverStand.position, true);
        }

        public void ReturnToWorkshop(CardboardRunner player)
        {
            if (!player || (!HoldsPlayer && !InHall(player.transform.position))) return;
            StopOperator();
            player.PlaceAtWorkAnchor(workshopLanding.position, true);
        }

        internal void SpawnAtShop(CardboardRunner player, CardboardCamera camera)
        {
            if (game.production) game.production.CancelPlayer();
            StopOperator();
            player.LeaveSewer();
            player.PlaceAtWorkAnchor(RecoveryPoint, true);
            var towardsLadder = Vector3.ProjectOnPlane(ladderBottom.position - RecoveryPoint, Vector3.up);
            var facing = Quaternion.LookRotation(towardsLadder);
            player.transform.rotation = facing;
            camera.transform.SetPositionAndRotation(RecoveryPoint + Vector3.up * 1.62f, facing);
            camera.AdoptCurrentView();
        }

        void StopOperator()
        {
            if (forklift && forklift.Driving) forklift.LeaveSeat();
            operating = false;
            climbBottom = null;
            climbEntry = null;
            HatchInMotion = false;
            ClearMotorCommands();
            railVelocity = slewVelocity = 0f;
        }

        void Update()
        {
            if (game.MultiplayerPrototype) return;
            TickStaffedDefects(Time.deltaTime);
            if (!HoldsPlayer) return;
            if (game.Ended || game.CaptureActive || game.EndingBusy)
            {
                ReturnToWorkshop(operatorPlayer);
                return;
            }
            if (forklift && forklift.Driving) return;

            if (game.PlayerBlocked || !Application.isFocused)
            {
                ClearMotorCommands();
                return;
            }

            if (HatchInMotion)
            {
                AnimateHatch(Time.deltaTime);
                return;
            }

            var keyboard = Keyboard.current;
            if (Cursor.lockState == CursorLockMode.Locked && keyboard != null) ReadControls(keyboard, Mouse.current, Time.deltaTime);
            else ClearMotorCommands();
        }

        void ReadControls(Keyboard keyboard, Mouse mouse, float dt)
        {
            if (climbBottom)
            {
                float forward = Axis(keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed,
                    keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed);
                Climb(forward * 2.5f * dt);
                return;
            }
            if (keyboard.fKey.wasPressedThisFrame && game.ConsumeCraneAccessKey())
            {
                LeaveControls();
                return;
            }

            railInput = Axis(keyboard.aKey.isPressed, keyboard.dKey.isPressed);
            slewInput = Axis(keyboard.qKey.isPressed, keyboard.eKey.isPressed);
            hoistInput = mouse != null ? Axis(mouse.leftButton.isPressed, mouse.rightButton.isPressed) : 0f;
            precision = keyboard.leftShiftKey.isPressed ? .3f : 1f;
            releaseLoad |= keyboard.spaceKey.wasPressedThisFrame;
            resetLoad |= keyboard.rKey.wasPressedThisFrame;
        }

        static float Axis(bool negative, bool positive) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        void ClearMotorCommands()
        {
            railInput = slewInput = hoistInput = 0f;
            precision = 1f;
            releaseLoad = resetLoad = false;
        }

        void FixedUpdate()
        {
            if (!coopReplica) Advance(Time.fixedDeltaTime);
        }

        void Advance(float dt)
        {
            if (!IsAvailable) return;
            faultDelay = Mathf.Max(0f, faultDelay - dt);
            if (operating) MoveCrane(dt);
            float winding = operating ? hoistInput * hoistSpeed * precision : 0f;
            if (forklift && forklift.Driving && !CarryingLoad)
                winding = Mathf.Clamp((hoistLine.Length - 3f) / dt, 0f, 2.7f);
            hoistLine.Drive(tip.position, winding, CarryingLoad, dt);

            if (truckPhase == TruckPhase.Parked) UpdateLoad(dt);
            else UpdateTruck(dt);
            releaseLoad = resetLoad = false;
        }

        void MoveCrane(float dt)
        {
            var railAxis = maximumRail.position - minimumRail.position;
            float cabSide = Vector3.Dot(slew.right, railAxis) < 0f ? -1f : 1f;
            railVelocity = Mathf.MoveTowards(railVelocity, cabSide * railInput * railSpeed * precision, 6f * dt);
            slewVelocity = Mathf.MoveTowards(slewVelocity, slewInput * slewSpeed * precision, 103f * dt);
            Vector3 position = chassis.localPosition;
            float next = position.x + railVelocity * dt;
            position.x = Mathf.Clamp(next, minimumRail.localPosition.x, maximumRail.localPosition.x);
            if (next != position.x) railVelocity = 0f;
            chassis.localPosition = position;
            float turn = slewVelocity * dt;
            slew.localRotation *= Quaternion.Euler(0f, turn, 0f);
            if (view) view.RotateWithSupport(turn);
            operatorPlayer.transform.position = driverStand.position;
        }

        string BoardStatus => activeLoad && activeLoad.Spilled ? "REPLACING SPILLED LOAD" :
                truckPhase == TruckPhase.Reversing ? "TRUCK REVERSING" :
                truckPhase != TruckPhase.Parked ? "TRUCK DEPARTING" :
                CarryingLoad ? (OnTrailer(activeLoad) ? "ON DECK / SPACE" : "LOAD ON HOOK") : "HOOK READY";
        string BoardCount => $"LOADS {deliveries}  /  TRUCK {truckDamage.Condition}%";
        internal string ControlStatus => coopReplica ? $"{remoteBoardStatus}   |   {remoteBoardCount}" : $"{BoardStatus}   |   {BoardCount}";

        void LateUpdate()
        {
            if (!coopReplica) UpdateLoadGauge(Time.unscaledDeltaTime);
        }

        void OnGUI()
        {
            if (!IsAvailable || game.MultiplayerPrototype || game.PlayerBlocked || game.CameraOverride ||
                game.CaptureActive || CardboardMarker.DrawingMode) return;
            string hint = operating ? "A/D  RAIL   Q/E  SLEW   MOUSE  HOIST   SPACE  RELEASE   R  RESET   F  EXIT" :
                climbEntry ? "LADDER UNROLLING" : climbBottom ? "W/S  CLIMB" :
                game.Focus && game.Focus.UsesCraneAccessKey ? game.FocusPrompt : null;
            if (string.IsNullOrEmpty(hint)) return;
            float width = Mathf.Min(Screen.width, 560f);
            GUI.Box(new Rect((Screen.width - width) * .5f, Screen.height * .77f, width, operating ? 53f : 28f),
                operating ? $"{ControlStatus}\n{hint}" : hint);
        }

        internal Transform[] PrepareCoopReplication(bool replica)
        {
            coopReplica = replica;
            var parts = new System.Collections.Generic.List<Transform>
            {
                chassis, slew, hook.transform, truck.transform, load.transform
            };
            hoistLine.AddCoopParts(parts);
            load.AddCoopParts(parts);
            if (forklift) forklift.AddCoopParts(parts);
            if (replica)
            {
                if (forklift) forklift.enabled = false;
                foreach (var item in parts)
                    if (item.TryGetComponent(out Rigidbody body))
                    {
                        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                        body.isKinematic = true;
                    }
            }
            return parts.ToArray();
        }

        internal void TickCoop(FactoryCoopControls input, float dt)
        {
            if (!HoldsPlayer || coopReplica) return;
            if (game.Ended || game.CaptureActive)
            {
                ReturnToWorkshop(operatorPlayer);
                return;
            }
            float lateral = Axis((input & FactoryCoopControls.Left) != 0, (input & FactoryCoopControls.Right) != 0);
            float forward = Axis((input & FactoryCoopControls.Back) != 0, (input & FactoryCoopControls.Forward) != 0);
            float lift = Axis((input & FactoryCoopControls.Primary) != 0, (input & FactoryCoopControls.Secondary) != 0);
            if (forklift && forklift.Driving) forklift.Control(false, lateral, forward, lift);
            else if (HatchInMotion) AnimateHatch(dt);
            else if (climbBottom) Climb(forward * 2.5f * dt);
            else
            {
                railInput = lateral;
                slewInput = Axis((input & FactoryCoopControls.Q) != 0, (input & FactoryCoopControls.E) != 0);
                hoistInput = lift;
                precision = (input & FactoryCoopControls.Precision) != 0 ? .3f : 1f;
            }
        }

        internal void CoopControl(FactoryCoopAction action)
        {
            if (forklift && forklift.Driving)
            {
                if (action == FactoryCoopAction.LeaveTool) forklift.Control(true, 0, 0, 0);
            }
            else if (operating)
            {
                if (action == FactoryCoopAction.LeaveTool) LeaveControls();
                if (action == FactoryCoopAction.ToolSpace) releaseLoad = true;
                if (action == FactoryCoopAction.ToolReset) resetLoad = true;
            }
        }

        internal void ReadCoopBoard(FactoryCoopCraneState state)
        {
            state.Status = BoardStatus;
            state.Counter = BoardCount;
            state.LadderRoll = accessLadder ? accessLadder.Progress : 0f;
        }

        internal void ApplyCoopBoard(FactoryCoopCraneState state)
        {
            remoteBoardStatus = state.Status;
            remoteBoardCount = state.Counter;
            if (accessLadder && float.IsFinite(state.LadderRoll)) accessLadder.ApplyReplica(state.LadderRoll);
        }

        internal int BreakableWallCount => breakableWalls.Length;

        internal void ReadCoopWalls(string[] damage)
        {
            for (int i = 0; i < breakableWalls.Length; i++)
                damage[i] = breakableWalls[i].DamageState;
        }

        internal bool ApplyCoopWalls(string[] damage)
        {
            if (damage?.Length != breakableWalls.Length) return false;
            for (int i = 0; i < breakableWalls.Length; i++)
                if (!breakableWalls[i].ApplyDamage(damage[i])) return false;
            return true;
        }

        void UpdateLoadGauge(float dt)
        {
            if (!operating || game.PlayerBlocked || game.CameraOverride || game.CaptureActive)
            {
                if (loadGauge) loadGauge.gameObject.SetActive(false);
                return;
            }
            if (!loadGauge)
            {
                var hud = game.mainMenu ? game.mainMenu.shiftHud : null;
                if (!hud) return;
                loadGauge = FactoryCraneGauge.Create(hud.transform);
            }
            loadGauge.gameObject.SetActive(true);
            bool spilled = activeLoad && activeLoad.Spilled;
            var deflection = CarryingLoad || spilled ? loadDeflection : Vector2.zero;
            // At the angle limit the gauge is orange. Time spent over it fills the final band.
            float stress = CarryingLoad ? .8f * Mathf.Clamp01(swingRatio) + .2f * Mathf.Clamp01(spillTime / OverloadHold) : 0f;
            loadGauge.Present(deflection, stress, spilled, dt);
        }

        void SampleLoadSwing()
        {
            Vector3 span = hook.position - tip.position;
            swingRatio = Vector3.Angle(Vector3.down, span) / spillAngle;
            var cabOffset = new Vector2(Vector3.Dot(span, slew.right), Vector3.Dot(span, slew.forward));
            loadDeflection = cabOffset.normalized * Mathf.Clamp01(swingRatio);
        }

        void OnDisable()
        {
            if (loadGauge) loadGauge.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (loadGauge) Destroy(loadGauge.gameObject);
        }

        void UpdateLoad(float dt)
        {
            if (resetLoad)
            {
                RestoreLoad(activeLoad ? activeLoad : load);
                hoistLine.ResetAt(tip.position, Mathf.Min(hoistLine.Length, 3f));
                return;
            }

            RecoverFallenLoad(load);
            if (!game.MultiplayerPrototype && assemblyLoad) RecoverFallenLoad(assemblyLoad);
            if (releasedLoad && (hook.position - releasedLoad.Eye).sqrMagnitude > .53f * .53f)
                releasedLoad = null;
            if (activeLoad) AdvancePayload(dt);
            if (operating && !activeLoad && !TryLatch(PickupPallet)) TryLatch(AssemblyPallet);
        }

        void RecoverFallenLoad(FactoryCraneLoad pallet)
        {
            if (pallet.Ready && pallet.Body.position.y < HomeFor(pallet).position.y - 3f)
                RestoreLoad(pallet);
        }

        void AdvancePayload(float dt)
        {
            var pallet = activeLoad;
            if (pallet.Spilled)
            {
                recoverTime -= dt;
                if (recoverTime <= 0f) RestoreLoad(pallet);
                return;
            }

            if (pallet.Attached)
            {
                SampleLoadSwing();
                if (releaseLoad)
                {
                    Vector3 movement = pallet.Body.linearVelocity;
                    movement.y = 0f;
                    bool motorRunning = Mathf.Abs(railVelocity) > .85f || Mathf.Abs(slewVelocity) > 9f;
                    if (motorRunning || (!OnTrailer(pallet) && movement.sqrMagnitude > 1.12f))
                    {
                        SpillLoad("Released the pallet while the crane was moving.");
                        return;
                    }
                    pallet.Detach();
                    releasedLoad = pallet;
                    attemptedLanding = true;
                    settleTime = 0f;
                    return;
                }
                latchTime += dt;
                spillTime = latchTime > .42f && swingRatio >= 1f ? spillTime + dt : 0f;
                if (spillTime >= OverloadHold) SpillLoad("Swung the crane load too hard.");
                return;
            }

            if (attemptedLanding)
            {
                bool still = pallet.Body.linearVelocity.sqrMagnitude <= .15f && pallet.Body.angularVelocity.sqrMagnitude <= .3f;
                settleTime = still ? settleTime + dt : 0f;
                if (settleTime >= .5f)
                {
                    attemptedLanding = false;
                    if (OnTrailer(pallet))
                    {
                        pallet.Secure();
                        carriedOnTruck = pallet.Body.position - truck.position;
                        deliveries++;
                        dispatchTime = .9f;
                        truckPhase = TruckPhase.Dispatching;
                        return;
                    }
                    if (!landingFault) Fault("Set the pallet down outside the marked trailer bay.");
                    ClearActiveLoad();
                }
            }
        }

        bool TryLatch(FactoryCraneLoad pallet)
        {
            // The hook and the pallet eye meet at the center coupling.
            if (!pallet || pallet == releasedLoad || (hook.position - pallet.Eye).sqrMagnitude > .29f * .29f ||
                Vector3.Dot(pallet.Body.rotation * Vector3.up, Vector3.up) <= .7f) return false;
            activeLoad = pallet;
            pallet.Attach(hook);
            SampleLoadSwing();
            latchTime = spillTime = 0f;
            landingFault = false;
            return true;
        }

        void SpillLoad(string reason)
        {
            activeLoad.Spill();
            recoverTime = 7f;
            Fault(reason);
        }

        bool OnTrailer(FactoryCraneLoad pallet)
        {
            Bounds zone = trailerZone.bounds;
            Bounds footprint = pallet.Footprint;
            return footprint.min.x >= zone.min.x && footprint.max.x <= zone.max.x &&
                footprint.min.z >= zone.min.z && footprint.max.z <= zone.max.z &&
                Mathf.Abs(footprint.min.y - zone.min.y) <= .12f &&
                Vector3.Dot(pallet.Body.rotation * Vector3.up, Vector3.up) > .94f;
        }

        internal void CheckTrailerContact(FactoryCraneLoad pallet, Collision collision)
        {
            if (activeLoad || pallet.Attached || !CanPickUp(pallet) ||
                (pallet == assemblyLoad && game.MultiplayerPrototype) ||
                !collision.collider.transform.IsChildOf(truck.transform)) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y <= .7f) continue;
                if (!OnTrailer(pallet)) return;
                activeLoad = pallet;
                attemptedLanding = true;
                landingFault = true;
                settleTime = 0f;
                return;
            }
        }

        void UpdateTruck(float dt)
        {
            if (truckPhase == TruckPhase.Dispatching)
            {
                dispatchTime -= dt;
                if (dispatchTime <= 0f) truckPhase = TruckPhase.Departing;
                return;
            }

            bool leaving = truckPhase == TruckPhase.Departing;
            Vector3 target = leaving ? tunnel.position : dock.position;
            Vector3 next = Vector3.MoveTowards(truck.position, target, (leaving ? 8.5f : 7f) * dt);
            truck.MovePosition(next);
            if (leaving) activeLoad.Body.MovePosition(next + carriedOnTruck);
            if (next != target) return;

            if (leaving)
            {
                activeLoad.ClearAssembly();
                activeLoad.gameObject.SetActive(false);
                truckDamage.Restore();
                truckPhase = TruckPhase.Reversing;
            }
            else
            {
                RestoreLoad(activeLoad);
                truckPhase = TruckPhase.Parked;
            }
        }

        Transform HomeFor(FactoryCraneLoad pallet) => pallet == assemblyLoad ? assemblyHome : loadHome;

        void RestoreLoad(FactoryCraneLoad pallet)
        {
            pallet.ResetLoad(this, HomeFor(pallet));
            if (pallet == releasedLoad) releasedLoad = null;
            if (pallet == activeLoad) ClearActiveLoad();
        }

        void ClearActiveLoad()
        {
            activeLoad = null;
            attemptedLanding = landingFault = false;
            settleTime = latchTime = spillTime = 0f;
            loadDeflection = Vector2.zero;
            swingRatio = 0f;
        }

        public void Hit(FactoryCraneImpact target, float speed, bool fromAbove)
        {
            if (truckPhase != TruckPhase.Parked || speed < (fromAbove ? 3.6f : 2.3f)) return;
            target.Damage(speed);
            if (attemptedLanding) landingFault = true;
            Fault(target.FaultMessage);
        }

        internal void HitWall(FactoryCraneWall wall, Collision collision)
        {
            if (coopReplica || !collision.rigidbody) return;
            bool hookStrike = collision.rigidbody == hook && !CarryingLoad;
            bool palletStrike = truckPhase == TruckPhase.Parked && activeLoad &&
                collision.rigidbody == activeLoad.Body && !activeLoad.Spilled &&
                (activeLoad.Attached || attemptedLanding);
            if (!hookStrike && !palletStrike) return;

            // A pallet can contact the wall at several corners in the same strike.
            Vector3 pointSum = Vector3.zero;
            float weight = 0f, speed = 0f;
            Vector3 velocity = collision.relativeVelocity;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contactPoint = collision.GetContact(i);
                float normalSpeed = Mathf.Abs(Vector3.Dot(velocity, contactPoint.normal));
                pointSum += contactPoint.point * normalSpeed;
                weight += normalSpeed;
                speed = Mathf.Max(speed, normalSpeed);
            }
            if (weight <= 0f) return;
            Vector3 contact = pointSum / weight;
            if (!wall.TakeImpact(contact, speed, hookStrike)) return;

            if (palletStrike && attemptedLanding) landingFault = true;
            if (FactoryFloorAudio.Instance) FactoryFloorAudio.Instance.Play(contact, speed);
            Fault(hookStrike ? "Hit a wall with the crane hook." : "Hit a wall with the crane pallet.");
        }

        void Fault(string reason)
        {
            if (faultDelay > 0f) return;
            if (game.RegisterMistake(reason, .5f)) faultDelay = 1.05f;
        }
    }
}
