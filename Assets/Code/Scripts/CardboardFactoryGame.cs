using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Cardboard
{
    [DefaultExecutionOrder(-50)]
    public class CardboardFactoryGame : MonoBehaviour
    {
        public static CardboardFactoryGame Instance {get;private set;}
        int craneAccessKeyFrame = -1;
        internal bool CraneAccessKeyUsed => craneAccessKeyFrame == Time.frameCount;
        public FactoryGear[] gears;
        public CardboardWorld crowd;
        public FactoryWorkerExpressions expressions;
        public FactoryIntro intro;
        public FactoryEnding ending;
        public FactoryFilmSession filmSession;
        public FactoryPaperDrama paperDrama;
        public FactoryNastyaLeraTrend nastyaLeraTrend {get;private set;}
        public FactoryForeheadTrend foreheadTrend {get;private set;}
        public FactoryLuciaTrend luciaTrend {get;private set;}
        public FactoryBeesTrend beesTrend {get;private set;}
        public bool FilmActive=>filmSession && filmSession.Active;
        public bool EndingBusy=>ending && ending.Active;
        public bool IntroBusy=>intro && intro.BlocksControls;
        public bool IntroActive=>intro && intro.Active;
        public Mesh[] gearMeshes,hubMeshes;
        public Material gearPaper,gearEdge,gearInk;
        public Transform victim,buttons,pins,pressHead,exitGate,captureStage;
        public Vector3[] patrol,workerPosts;
        public FactoryWorkbench workbench;
        public FactoryWorkstation station;
        public FactoryCaptureSequence captureSequence;
        public FactoryMainMenu mainMenu;
        public FactoryLunch lunch;
        public FactoryInstruction instruction;
        public FactoryObjectCarry objectCarry;
        public FactoryDoor exitDoor;
        public FactoryRatHunt ratHunt;
        public FactoryKitchen kitchen;
        public FactoryCraneJob craneJob;
        public FactoryProductionLine production;
        public FactoryTackYard tackYard;
        [SerializeField] FactoryWaterRack waterRack;
        [SerializeField] FactoryGearLauncher gearLauncher;
        internal R82C4916 R82C4916Item { get; private set; }
        public bool HandsBusy => (!MultiplayerPrototype && tackYard && tackYard.Held) ||
            (objectCarry && (objectCarry.Held || !MultiplayerPrototype && (objectCarry.HeldWaterTool || objectCarry.HeldLauncher))) || (!(MultiplayerPrototype && CoopActionLens) &&
            ((lunch && lunch.LocalCarrying) || (production && production.Carrying && (!MultiplayerPrototype || CoopLocalProduction))));
        public bool MenuActive => mainMenu && mainMenu.BlocksGameplay;
        public bool CaptureActive => captureSequence && captureSequence.Active;
        internal FactoryPaperActions PaperActions { get; private set; }
        internal bool RatActionActive => ratHunt && ratHunt.LocalHandling;
        public FactoryWorkstation[] stations;
        public int CurrentOrder {get;private set;}
        public Material[] finishMaterials;
        public bool DippingPart {get;private set;}
        public FactoryState State {get;private set;}
        public FactoryDeath Death {get;private set;}
        public float Suspicion {get;private set;}
        public float Disguise {get;private set;}
        public int Repairs {get;private set;}
        public const int MistakeLimit=3;
        public const int RequiredRepairs=6;
        public int RepairGoal=>Mathf.Min(RequiredRepairs,gears.Length);
        public int OrderedType=>Memorized?Memorized.recipe.Type:0;
        readonly HashSet<int> faultHistory=new HashSet<int>();
        float nextFault;
        public float Mistakes {get;private set;}
        public IReadOnlyList<string> MistakeReasons => mistakeReasons;
        public string LastMistakeReason {get;private set;} = "";
        readonly List<string> mistakeReasons=new List<string>();
        public float ShiftRemaining {get;private set;}
        public bool HasPart {get;private set;}
        public FactoryRecipe HeldRecipe {get;private set;}
        public FactoryGear Memorized {get;private set;}
        public FactoryInteractable Focus {get;private set;}
        public string Message {get;private set;}
        public float MessageUntil {get;private set;}
        public bool Pretending {get;private set;}
        public bool Ended => State==FactoryState.Captured || State==FactoryState.Dead || State==FactoryState.Escaped;
        internal bool MultiplayerPrototype { get; set; }
        internal bool CoopInputBlocked { get; set; }
        internal bool CoopLocalTray { get; set; }
        internal bool CoopLocalHands { get; set; }
        internal bool CoopLocalCrane { get; set; }
        internal bool CoopLocalProduction { get; set; }
        internal bool CoopKitchenAuthority { get; set; }
        internal bool CoopLocalKitchen { get; set; }
        internal FactoryCoopPlayer CoopLocalPlayer { get; set; }
        internal void SetCoopPresentation(FactoryInteractable focus, bool pretending)
        {
            Focus = focus;
            Pretending = pretending;
        }
        internal Transform CoopActionLens { get; set; }
        internal Transform ActionLens => CoopActionLens ? CoopActionLens : Camera.main ? Camera.main.transform : null;
        internal bool CoopToolView { get; set; }
        internal FactoryCoopPose CoopToolCamera { get; set; }
        internal bool CoopCaptureView { get; set; }
        internal FactoryCoopPose CoopCaptureCamera { get; set; }
        public bool PlayerBlocked => ActivityBlocksPlayer || (PaperActions && PaperActions.Blocking);
        internal bool ActivityBlocksPlayer => MultiplayerPrototype
            ? !Application.isFocused || CoopInputBlocked || Ended
            : MenuActive || FilmActive || Ended || IntroBusy || EndingBusy ||
                (CardboardRunner.Player && CardboardRunner.Player.IsTackDown) ||
                (!CaptureActive && (DippingPart || (workbench && workbench.ConsumesMouse) || (station && station.ConsumesMouse) || (kitchen && kitchen.Preparing) || (production && production.HoldsPlayer)));
        public bool CameraOverride => MultiplayerPrototype ? CoopCaptureView || CoopToolView ||
            captureSequence && captureSequence.CameraControlled || ending && ending.CameraControlled :
            (mainMenu && mainMenu.OwnsCamera) || (paperDrama && paperDrama.Active) || (!FilmActive && ((captureSequence && captureSequence.CameraControlled) || IntroBusy || (ending && ending.CameraControlled)));
        public Vector3 CameraPosition => MultiplayerPrototype ? (CoopCaptureView ? CoopCaptureCamera.Position :
            CoopToolView ? CoopToolCamera.Position : ending && ending.CameraControlled ? ending.CameraPosition : captureSequence.CameraPosition) :
            mainMenu && mainMenu.OwnsCamera?mainMenu.CameraPosition:(paperDrama && paperDrama.Active)?paperDrama.CameraPosition:IntroBusy?intro.CameraPosition:ending && ending.CameraControlled?ending.CameraPosition:captureSequence.CameraPosition;
        public Quaternion CameraRotation => MultiplayerPrototype ? (CoopCaptureView ? CoopCaptureCamera.Rotation :
            CoopToolView ? CoopToolCamera.Rotation : ending && ending.CameraControlled ? ending.CameraRotation : captureSequence.CameraRotation) :
            mainMenu && mainMenu.OwnsCamera?mainMenu.CameraRotation:(paperDrama && paperDrama.Active)?paperDrama.CameraRotation:IntroBusy?intro.CameraRotation:ending && ending.CameraControlled?ending.CameraRotation:captureSequence.CameraRotation;
        public bool ReadyToLeave => RepairGoal>0 && Repairs>=RepairGoal && WorkingGears==gears.Length;
        public int WorkingGears {get { int count=0;foreach(var gear in gears) if(!gear.broken) count++;return count; } }
        float jumpWatch,runSeen,runGrace;
        bool runCharged;
        GameObject carried;
        internal Transform HeldGear => HasPart && carried ? carried.transform : null;
        [SerializeField] FactoryItemInventory itemInventory;
        [SerializeField] CardboardRunner[] productionWorkers = System.Array.Empty<CardboardRunner>();
        internal bool SewerToolsEquipped => MultiplayerPrototype || !itemInventory || itemInventory.SewerToolsEquipped;
        FactorySound sound;
        Vector3 pressHome,gateHome;

        void Awake()
        {
            R82C4916Item=gameObject.AddComponent<R82C4916>();
            Instance=this;filmSession=GetComponent<FactoryFilmSession>();
            if(!filmSession)filmSession=gameObject.AddComponent<FactoryFilmSession>();
            paperDrama=GetComponent<FactoryPaperDrama>();
            if(!paperDrama)paperDrama=gameObject.AddComponent<FactoryPaperDrama>();
            nastyaLeraTrend=gameObject.AddComponent<FactoryNastyaLeraTrend>();
            foreheadTrend=gameObject.AddComponent<FactoryForeheadTrend>();
            luciaTrend=gameObject.AddComponent<FactoryLuciaTrend>();
            beesTrend=gameObject.AddComponent<FactoryBeesTrend>();
            PaperActions=gameObject.AddComponent<FactoryPaperActions>();
        }
        void Start()
        {
            sound=gameObject.AddComponent<FactorySound>();
            pressHome=pressHead.localPosition;gateHome=exitGate.localPosition;
            ResetShift();
        }
        public void ResetShift()
        {
            if (PaperActions) PaperActions.CancelAll();
            RestoreCutWorkers();
            if (itemInventory) itemInventory.Clear();
            if(R82C4916Item)R82C4916Item.Clear();
            if (CardboardRunner.Player) CardboardRunner.Player.LeaveSewer();
            if(nastyaLeraTrend)nastyaLeraTrend.Stop(false);
            if(foreheadTrend)foreheadTrend.Stop(false);
            if(luciaTrend)luciaTrend.Stop(false);
            if(beesTrend)beesTrend.Stop(false);
            if(paperDrama)paperDrama.Stop(false);if(filmSession)filmSession.Stop(false);if(ending)ending.Cancel();
            if(intro)intro.Cancel();
            if(captureSequence) captureSequence.Cancel();
            State=FactoryState.Working;Suspicion=0;Disguise=100;Repairs=0;Mistakes=0;ShiftRemaining=240;
            if(ratHunt) ratHunt.ResetHunt();
            mistakeReasons.Clear();LastMistakeReason="";runSeen=runGrace=0;runCharged=false;
            HasPart=false;Pretending=false;Memorized=null;
            DippingPart=false;
            if(lunch) lunch.ResetLunch();
            if(tackYard) tackYard.ResetYard();
            if(objectCarry)objectCarry.Clear();
            if (!MultiplayerPrototype && gearLauncher) gearLauncher.ResetLauncher();
            if (!MultiplayerPrototype && waterRack)
            {
                waterRack.ResetTools();
                foreach (var sheet in GetComponentsInChildren<FactorySoakedCardboard>(true)) sheet.ResetShift();
            }
            if(kitchen) kitchen.ResetKitchen();
            if(production) production.ResetLine();
            if(craneJob) craneJob.ResetJob();
            foreach(var prop in GetComponentsInChildren<FactoryPhysicsProp>(true))
            {
                if(kitchen && kitchen.OwnsHeld(prop))continue;
                if(prop.workbenchPart){prop.gameObject.SetActive(false);Destroy(prop.gameObject);}else prop.ResetHome();
            }
            foreach(var reaction in GetComponentsInChildren<FactoryWorkerImpact>())
            {
                reaction.ResetReaction();
                reaction.ClearStaples();
            }
            if(instruction) instruction.ResetFloor();
            if(workbench) workbench.ResetMachine();
            if(station) station.ResetMachine();
            jumpWatch=0;
            if(carried){carried.SetActive(false);Destroy(carried);carried=null;}
            foreach(var gear in gears) gear.SetBroken(false);
            faultHistory.Clear();nextFault=0;SetOrder(0);BreakRandomGear();
            victim.gameObject.SetActive(false);buttons.gameObject.SetActive(false);pins.gameObject.SetActive(false);
            pressHead.localPosition=pressHome;exitGate.localPosition=gateHome;
            foreach(var door in GetComponentsInChildren<FactoryDoor>(true))door.SetOpen(false,true);
            if (PaperActions) PaperActions.ResetShift();
            if(expressions)expressions.ResetShift();
            Toast("Your work order is printing at your workstation.",9);
        }
        void Update()
        {
            var keyboard=Keyboard.current;
            if(!MenuActive && mainMenu && keyboard!=null && keyboard.escapeKey.wasPressedThisFrame)
            {
                if(nastyaLeraTrend && nastyaLeraTrend.Active) nastyaLeraTrend.Stop();
                if(foreheadTrend && foreheadTrend.Active) foreheadTrend.Stop();
                if(luciaTrend && luciaTrend.Active) luciaTrend.Stop();
                if(beesTrend && beesTrend.Active) beesTrend.Stop();
                mainMenu.ReturnToMenu();return;
            }
            if(FilmActive){Focus=null;return;}if(MenuActive || CaptureActive || IntroBusy || EndingBusy) return;
            if(Ended)
            {
                if((State==FactoryState.Dead || State==FactoryState.Escaped) && keyboard!=null && keyboard.enterKey.wasPressedThisFrame) Restart();
                return;
            }
            if(!CardboardRunner.Player) return;
            if(keyboard!=null && keyboard.tKey.isPressed && keyboard.uKey.isPressed && keyboard.oKey.isPressed &&
                (keyboard.tKey.wasPressedThisFrame || keyboard.uKey.wasPressedThisFrame || keyboard.oKey.wasPressedThisFrame) && CompleteRepairsShortcut())return;
            float dt=Time.deltaTime;if(IntroActive){UpdateFocus();if(keyboard!=null && keyboard.eKey.wasPressedThisFrame && !CardboardMarker.DrawingMode)Interact();return;}
            bool hunting = ratHunt && CardboardRunner.Player.InSewer;
            if (!hunting)
            {
                TickShiftClock(dt);if(Ended || CaptureActive) return;
                TickFaults(dt);if(lunch) lunch.TickSchedule(dt);
            }
            Pretending=keyboard!=null && keyboard.cKey.isPressed && !CardboardMarker.DrawingMode && !PlayerBlocked;
            var worker = UpdateFocus();
            bool usingPaperActions = PaperActions && PaperActions.ReadInput(keyboard, worker);
            if(keyboard!=null && !usingPaperActions && !PlayerBlocked && !CardboardMarker.DrawingMode)
            {
                if (Focus && Focus.UsesCraneAccessKey)
                {
                    if (!MultiplayerPrototype && keyboard.fKey.wasPressedThisFrame && ConsumeCraneAccessKey()) Interact();
                }
                else if (keyboard.eKey.wasPressedThisFrame) Interact();
            }
            if(hunting || CaptureActive) return;
            if(ReadyToLeave && !exitDoor) exitGate.localPosition=Vector3.Lerp(exitGate.localPosition,gateHome+Vector3.right*2.5f,dt*2);
            bool watched=IsWatched();
            ObserveConduct(watched,CardboardRunner.Player.speed,CardboardRunner.Player.JumpHeight,station && station.IsPumpingPlayer,dt);
        }
        public bool CompleteRepairsShortcut()
        {
            if(MenuActive || Ended || CaptureActive || IntroActive || EndingBusy || !CardboardRunner.Player)return false;
            if(station)station.EndGrip(false);
            if(workbench)workbench.EndGrip(false);
            if(objectCarry)objectCarry.Release(false);
            if(lunch && lunch.Carrying)lunch.CancelCarry();
            if(DippingPart)CancelDip();
            if(HasPart)ReleasePart(false);
            foreach(var gear in gears)gear.SetBroken(false);
            Repairs=RepairGoal;SetOrder(0);nextFault=float.PositiveInfinity;Focus=null;
            if(ending)ending.Begin();
            return true;
        }
        public bool IsWatched()=>FindWitness()!=null;
        public CardboardRunner FindWitness()
        {
            return CardboardRunner.Player ? FindWitness(CardboardRunner.Player.transform.position) : null;
        }
        internal CardboardRunner FindWitness(Vector3 position)
        {
            return FindObserver(position + Vector3.up * 1.5f, true);
        }

        public CardboardRunner NearestWorker()
        {
            return CardboardRunner.Player ? FindObserver(CardboardRunner.Player.transform.position, false) : null;
        }

        CardboardRunner FindObserver(Vector3 position, bool requireSight)
        {
            CardboardRunner chosen = null;
            float nearest = requireSight ? 5.5f * 5.5f : float.PositiveInfinity;
            if (crowd && crowd.runners != null) Compare(crowd.runners, 1 << 8);
            if (!MultiplayerPrototype) Compare(productionWorkers, ~((1 << 9) | (1 << CardboardMarkerHand.HandLayer)));
            return chosen;

            void Compare(System.Collections.Generic.IList<CardboardRunner> workers, int occlusionMask)
            {
                for (int i = 0; i < workers.Count; i++)
                {
                    var worker = workers[i];
                    if (!worker || worker.isPlayer || worker.IsTackDown || worker.Injured || worker.IsDetached || !worker.gameObject.activeInHierarchy) continue;
                    var feet = worker.transform.position;
                    float distance = (feet - position).sqrMagnitude;
                    if (distance >= nearest || requireSight && Physics.Linecast(feet + Vector3.up * 1.7f,
                        position, occlusionMask, QueryTriggerInteraction.Ignore)) continue;
                    chosen = worker;
                    nearest = distance;
                }
            }
        }
        public void TickFaults(float dt)
        {
            if(MenuActive || Ended || CaptureActive || IntroActive || EndingBusy || CurrentOrder!=0 || Repairs>=RepairGoal)return;
            nextFault-=Mathf.Max(0,dt);if(nextFault<=0)BreakRandomGear();
        }
        public bool BreakRandomGear()
        {
            if(CurrentOrder!=0 || Repairs>=RepairGoal)return false;
            var choices=new List<int>();
            for(int i=0;i<gears.Length;i++)if(gears[i] && !gears[i].broken && !faultHistory.Contains(i))choices.Add(i);
            // Keep the shift progressing even when every available socket has already failed once.
            if(choices.Count==0)for(int i=0;i<gears.Length;i++)if(gears[i] && !gears[i].broken)choices.Add(i);
            if(choices.Count==0)return false;
            int selected=choices[Random.Range(0,choices.Count)];faultHistory.Add(selected);
            gears[selected].SetBroken(true);SetOrder(selected+1);return true;
        }
        public Vector3 WorkerTarget(CardboardRunner worker,out float speed)
        {
            if(State==FactoryState.Chased)
            { speed=6.6f;return captureSequence?captureSequence.WorkerWaypoint(worker):CardboardRunner.Player.transform.position; }
            if(lunch && lunch.diners && lunch.diners.TryTarget(worker,out var lunchTarget,out speed)) return lunchTarget;
            if(worker.personality>=2 && worker.personality<=4 && workerPosts!=null && workerPosts.Length==3)
            { speed=1.2f;return workerPosts[worker.personality-2]; }
            speed=1.15f+(worker.personality%3)*.18f;
            int point=(Mathf.FloorToInt(Time.time/(7+worker.personality%3))+worker.personality)%patrol.Length;
            return patrol[point];
        }
        public bool RegisterMistake(string reason,float stars=1f,CardboardRunner witness=null,FactoryWorkerEmotion emotion=FactoryWorkerEmotion.Machine)
        {
            if((MenuActive && !MultiplayerPrototype) || Ended || CaptureActive || EndingBusy ||
                Mistakes>=MistakeLimit || stars<=0 || float.IsNaN(stars) || float.IsInfinity(stars)) return false;
            LastMistakeReason=string.IsNullOrWhiteSpace(reason)?"Shift rules violation.":reason;
            mistakeReasons.Add(LastMistakeReason);Mistakes=Mathf.Min(MistakeLimit,Mistakes+stars);
            Suspicion=100f*Mistakes/MistakeLimit;Disguise=100-Mistakes*25;
            Toast(LastMistakeReason,7);
            if(sound) sound.Play("wrong");
            var observer=witness?witness:NearestWorker();
            if(observer){var reaction=observer.GetComponent<FactoryWorkerImpact>();if(reaction)reaction.Notice(2.7f,emotion);}
            if(Mistakes>=MistakeLimit) Capture(FactoryDeath.Press);
            return true;
        }
        public void ObserveConduct(bool watched,float speed,float jump,bool pumping,float dt)
        {
            if(Ended || EndingBusy) return;
            if(watched && speed>4.1f)
            {
                runSeen+=Mathf.Max(0,dt);runGrace=0;
                if(!runCharged && runSeen>=.75f)
                { runCharged=true;RegisterMistake("Workers noticed you running.",.5f,FindWitness(),FactoryWorkerEmotion.Run); }
            }
            else
            {
                runGrace+=Mathf.Max(0,dt);
                if(runGrace>=.5f) {runSeen=0;runCharged=false;}
            }
            if(watched && jump>.3f && jumpWatch<=.3f && !pumping)
                RegisterMistake("Workers noticed you jumping away from the pump.",.5f,FindWitness(),FactoryWorkerEmotion.Jump);
            jumpWatch=jump;
        }
        public void TickShiftClock(float dt)
        {
            if((MenuActive && !MultiplayerPrototype) || Ended || IntroActive || EndingBusy) return;
            ShiftRemaining=Mathf.Max(0,ShiftRemaining-Mathf.Max(0,dt));
        }
        // Compatibility for the preserved legacy machine's discrete jam event.
        public void AddSuspicion(float amount)
        { if(amount>0) RegisterMistake("Incorrect machine operation."); }
        readonly RaycastHit[] focusHits=new RaycastHit[128];
        static readonly IComparer<RaycastHit> hitOrder=Comparer<RaycastHit>.Create((a,b)=>a.distance.CompareTo(b.distance));
        CardboardRunner UpdateFocus()
        {
            Focus=null;var cam=Camera.main;if(!cam || PlayerBlocked || RatActionActive || CardboardMarker.DrawingMode || (craneJob && craneJob.HoldsPlayer)) return null;
            Focus=TargetForRay(cam.ViewportPointToRay(new Vector3(.5f,.5f)), null, !MultiplayerPrototype, out var worker);
            return worker;
        }
        public FactoryInteractable TargetForRay(Ray ray, Collider ignored = null)
            => TargetForRay(ray, ignored, false, out _);

        FactoryInteractable TargetForRay(Ray ray, Collider ignored, bool findWorker, out CardboardRunner worker)
        {
            worker = null;
            bool handsBusy = !MultiplayerPrototype && HandsBusy;
            var held = findWorker && itemInventory ? FactoryItemInventory.HeldObject(this) : null;
            int excluded = 1 << CardboardMarkerHand.HandLayer;
            if (!findWorker || handsBusy || HasPart) excluded |= 1 << 9;
            var hits=focusHits;int count=Physics.RaycastNonAlloc(ray,hits,3.5f,~excluded,QueryTriggerInteraction.Collide);
            System.Array.Sort(hits,0,count,hitOrder);
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(ignored && hit.collider==ignored || held && hit.collider.transform.IsChildOf(held))continue;
                if (hit.collider.gameObject.layer == 9)
                {
                    if (hit.distance <= FactoryPaperActions.Reach && hit.collider is CharacterController &&
                        hit.collider.TryGetComponent(out CardboardRunner runner) && !runner.isPlayer && !runner.IsDetached)
                    {
                        worker = runner;
                        return null;
                    }
                    continue;
                }
                if(kitchen && kitchen.IgnoreHeldCollider(hit.collider))continue;
                // The liquid, rim and outside of a vessel all select the same bath.
                // Resolve the first visible vessel only, so walls still block interaction.
                var owner=hit.collider.GetComponentInParent<FactoryWorkstation>();
                if(owner && owner.isPlayerStation && !handsBusy)
                    foreach(var bath in owner.baths)
                        if(bath && hit.collider.transform.IsChildOf(bath))
                        {
                            var control=bath.GetComponentInChildren<FactoryStationControl>();
                            if(control)return control.GetComponent<FactoryInteractable>();
                        }
                if(hit.collider.isTrigger && !hit.collider.GetComponentInParent<FactoryInteractable>())continue;
                var station=hit.collider.GetComponentInParent<FactoryWorkstation>();
                if(station && !hit.collider.GetComponentInParent<FactoryInteractable>())
                {
                    for(int j=i+1;j<count;j++)
                    {
                        var control=hits[j].collider.GetComponent<FactoryStationControl>();
                        if(control && control.station==station && hits[j].distance-hit.distance<=.45f)
                        {
                            var stationTarget = control.GetComponent<FactoryInteractable>();
                            return !handsBusy || findWorker && itemInventory && stationTarget && IsInventoryPickup(stationTarget)
                                ? stationTarget : null;
                        }
                    }
                }
                var target = hit.collider.GetComponentInParent<FactoryPalletAssembly>() is { } pallet && pallet.Active
                    ? pallet.Target
                    : hit.collider.GetComponentInParent<FactoryInteractable>();
                if (target && target.action == FactoryAction.RatFood &&
                    (!ratHunt || !(MultiplayerPrototype ? ratHunt.CanStartPickup : ratHunt.CanGrab) ||
                    !target.GetComponent<FactoryRatTarget>().Available))
                    continue;
                if (target && target.action == FactoryAction.RatDelivery && (!ratHunt || !MultiplayerPrototype && !ratHunt.CanDeliver))
                    continue;
                if (target && target.action == FactoryAction.Crane && (!craneJob || !craneJob.IsAvailable))
                    return null;
                if (findWorker && !target && PaperActions && hit.distance <= FactoryPaperActions.Reach)
                    worker = hit.collider.GetComponentInParent<CardboardRunner>();
                return handsBusy && target && !CanUseWithBusyHands(target) &&
                    !(findWorker && itemInventory && IsInventoryPickup(target)) ? null : target;
            }
            return null;
        }

        public string FocusPrompt
        {
            get
            {
                bool carryingGear=MultiplayerPrototype ? CoopLocalPlayer != null && CoopLocalPlayer.Hand.HasPart : HasPart;
                if(kitchen && kitchen.KnifeHeld && (!MultiplayerPrototype || CoopLocalKitchen))return "";
                if(production && production.PlacingRepairPatch)return "RELEASE LMB TO FIT  /  RMB - CANCEL";
                if(Focus && Focus.TryGetComponent(out FactoryKitchenControl kitchenControl))return kitchenControl.Prompt;
                if(Focus && Focus.action==FactoryAction.Production && !string.IsNullOrEmpty(Focus.prompt))return Focus.prompt;
                if(Focus && Focus.TryGetComponent(out FactoryWorkerRepair repair))return repair.Prompt(this);
                if (Focus && Focus.action == FactoryAction.PackPallet && !carryingGear &&
                    Focus.GetComponentInParent<FactoryPalletAssembly>() is { } assembly) return assembly.WaitingPrompt;
                if(production && production.Carrying && (!MultiplayerPrototype || CoopLocalProduction))return production.HeldPrompt;
                if (!MultiplayerPrototype && objectCarry && (objectCarry.HeldWaterTool || objectCarry.HeldLauncher)) return objectCarry.Prompt;
                if(objectCarry && objectCarry.Held && (!MultiplayerPrototype || CoopLocalKitchen))return kitchen && kitchen.OwnsHeld(objectCarry.Held)?kitchen.HeldPrompt(objectCarry.Held):objectCarry.Prompt;
                if(lunch && lunch.LocalCarrying && lunch.NearDestination)return lunch.DeliveryPrompt;
                if(!Focus) return carryingGear && objectCarry?objectCarry.Prompt:"";
                if(Focus.action==FactoryAction.Lunch)
                {
                    var lunchControl=Focus.GetComponent<FactoryLunchControl>();
                    return lunchControl?lunchControl.Prompt:"";
                }
                if(Focus.TryGetComponent(out FactoryKitchenFood food))
                    return kitchen && kitchen.CanResumePeeling(food)?"E - PEEL POTATO ON BOARD":food.PickupPrompt;
                if(Focus.action==FactoryAction.Door) return Focus.GetComponentInParent<FactoryDoor>().Prompt;
                if(Focus.action==FactoryAction.Bench) return "";
                if(Focus.action==FactoryAction.Gear) return Focus.gear.broken && carryingGear?"E - INSTALL GEAR":"";
                if(Focus.action==FactoryAction.SewerAccess && ratHunt && carryingGear) return "Put the gear down before descending";
                if(Focus.action==FactoryAction.Exit) return ReadyToLeave?"E - FINISH SHIFT AND LEAVE":"Exit unlocks after six repairs";
                return Focus.prompt;
            }
        }
        bool CanUseWithBusyHands(FactoryInteractable target) =>
            target.action==FactoryAction.Lunch || target.action==FactoryAction.Door ||
            target.action==FactoryAction.Production && production && production.Carrying ||
            target.action==FactoryAction.WorkerRepair &&
                ((production && production.HasRepairBlank) || (objectCarry && objectCarry.HoldingStapler)) ||
            target.action==FactoryAction.Kitchen && target.TryGetComponent(out FactoryKitchenControl control) && control.AcceptsHeld;

        bool IsInventoryPickup(FactoryInteractable target) => target.action switch
        {
            FactoryAction.Instruction => instruction && instruction.physical && !instruction.Held,
            FactoryAction.PhysicsProp => target.GetComponentInParent<FactoryPhysicsProp>() is { Packed: false } &&
                !(kitchen && target.TryGetComponent(out FactoryKitchenFood food) && kitchen.CanResumePeeling(food)),
            FactoryAction.WaterTool or FactoryAction.GearLauncher or FactoryAction.TackMine => true,
            FactoryAction.Lunch => target.TryGetComponent(out FactoryLunchControl meal) && !meal.serve &&
                meal.lunch && meal.lunch.State == LunchState.Ready,
            FactoryAction.Station => target.TryGetComponent(out FactoryStationControl stationControl) &&
                stationControl.part == StationPart.Output && stationControl.station && stationControl.station.OutputReady,
            FactoryAction.Bench => target.TryGetComponent(out WorkbenchControl benchControl) &&
                benchControl.part == WorkbenchPart.Output && benchControl.machine && benchControl.machine.Finished &&
                !benchControl.machine.Clamped && !benchControl.machine.GuardClosed,
            FactoryAction.Production => production && production.IsPickupTarget(target),
            FactoryAction.Kitchen => target.TryGetComponent(out FactoryKitchenControl control) && control.IsPickup,
            _ => false
        };

        bool PickUp(FactoryInteractable target) => target.action switch
        {
            FactoryAction.Instruction => instruction && instruction.Take(),
            FactoryAction.PhysicsProp => target.GetComponentInParent<FactoryPhysicsProp>() is { } prop && prop.Take(this),
            FactoryAction.WaterTool => objectCarry && target.TryGetComponent(out FactoryWaterTool water) && objectCarry.TakeWaterTool(water),
            FactoryAction.GearLauncher => objectCarry && target.TryGetComponent(out FactoryGearLauncher launcher) && objectCarry.TakeLauncher(launcher),
            FactoryAction.TackMine => !MultiplayerPrototype && tackYard && target.TryGetComponent(out FactoryTackMine mine) && tackYard.Take(mine),
            FactoryAction.Lunch => target.TryGetComponent(out FactoryLunchControl meal) && meal.Use(),
            FactoryAction.Station => target.TryGetComponent(out FactoryStationControl stationControl) && stationControl.Use(),
            FactoryAction.Bench => target.TryGetComponent(out WorkbenchControl benchControl) && benchControl.machine &&
                benchControl.machine.Operate(benchControl.part),
            FactoryAction.Production => production && production.Use(target, CardboardRunner.Player),
            FactoryAction.Kitchen => target.TryGetComponent(out FactoryKitchenControl control) && control.PickUp(),
            _ => false
        };

        internal bool ConsumeCraneAccessKey()
        {
            if (CraneAccessKeyUsed) return false;
            craneAccessKeyFrame = Time.frameCount;
            return true;
        }

        public void Interact()
        {
            if(Ended || RatActionActive || (craneJob && craneJob.HoldsPlayer))return;
            if (!MultiplayerPrototype && Focus && Focus.TryGetComponent(out FactoryKitchenControl bell) &&
                bell.action == KitchenAction.Bell)
            {
                if (bell.Use()) Focus = null;
                return;
            }
            if (!MultiplayerPrototype && itemInventory && Focus && !(lunch && lunch.NearDestination) && IsInventoryPickup(Focus))
            {
                var pickup = Focus;
                if (itemInventory.TryPickUp(() => PickUp(pickup))) Focus = null;
                return;
            }
            if (!MultiplayerPrototype && objectCarry && objectCarry.HeldWaterTool && objectCarry.HeldWaterTool.CanRefill)
            {
                objectCarry.HeldWaterTool.Refill();
                return;
            }
            if(!MultiplayerPrototype && tackYard && tackYard.ArmHeld())return;
            if(kitchen && kitchen.ReturnUtensil())return;
            if(instruction && instruction.Held){instruction.Flip();return;}
            if(lunch && lunch.NearDestination)
            {
                if(!lunch.TryServe())Toast("HOLD THE TRAY LEVEL, THEN PRESS E.",1.5f);
                return;
            }
            if(!Focus)return;
            if (!MultiplayerPrototype && HasPart && Focus.action == FactoryAction.PackPallet &&
                Focus.GetComponentInParent<FactoryPalletAssembly>() is { } assembly && assembly.PackFromHand(this))
            {
                Focus = null;
                return;
            }
            if(HandsBusy && !CanUseWithBusyHands(Focus)) return;
            switch(Focus.action)
            {
                case FactoryAction.Door:
                    var door=Focus.GetComponentInParent<FactoryDoor>();if(door)door.Toggle();break;
                case FactoryAction.Instruction:
                    PickUp(Focus);break;
                case FactoryAction.PhysicsProp:
                    if(kitchen && Focus.TryGetComponent(out FactoryKitchenFood food) && kitchen.ResumePeeling(food))break;
                    PickUp(Focus);break;
                case FactoryAction.Gear:
                    if(HasPart && Focus.gear.broken) TryInstall(Focus.gear);else ReadBlueprint(Focus.gear);break;
                case FactoryAction.Blueprint: ReadBlueprint(Focus.gear);break;
                case FactoryAction.Bench:
                    var control=Focus.GetComponent<WorkbenchControl>();if(control) control.Use();break;
                case FactoryAction.Station:
                    var stationControl=Focus.GetComponent<FactoryStationControl>();if(stationControl) stationControl.Use();break;
                case FactoryAction.Exit:
                    TryExit();break;
                case FactoryAction.Lunch:
                    var lunchControl=Focus.GetComponent<FactoryLunchControl>();if(lunchControl) lunchControl.Use();break;
                case FactoryAction.SewerAccess:
                    if (!IntroActive && State != FactoryState.Chased && (!ratHunt || !HasPart) && Focus.TryGetComponent(out FactorySewerAccess access))
                    {
                        access.Use(CardboardRunner.Player);
                        Focus = null;
                    }
                    break;
                case FactoryAction.RatFood:
                    if (ratHunt && (!R82C4916Item || !R82C4916Item.Drawn) &&
                        Focus.TryGetComponent(out FactoryRatTarget target) && ratHunt.TryCollect(target))
                        Focus = null;
                    break;
                case FactoryAction.RatDelivery:
                    if (ratHunt && ratHunt.Deliver()) Focus = null;
                    break;
                case FactoryAction.Kitchen:
                    if (Focus.TryGetComponent(out FactoryKitchenControl kitchenControl) && kitchenControl.Use()) Focus = null;
                    break;
                case FactoryAction.Crane:
                    if (craneJob && !HasPart && Focus.TryGetComponent(out FactoryCraneControl craneControl) &&
                        craneJob.Use(CardboardRunner.Player, craneControl.access)) Focus = null;
                    break;
                case FactoryAction.Production:
                    if (production && production.Use(Focus, CardboardRunner.Player)) Focus = null;
                    break;
                case FactoryAction.WaterTool:
                case FactoryAction.GearLauncher:
                case FactoryAction.TackMine:
                    if (PickUp(Focus)) Focus = null;
                    break;
            }
        }
        public bool TryExit(bool atCorridorEnd=false)
        {
            if(MultiplayerPrototype) return false;
            if(ending && ending.Active){if(atCorridorEnd)ending.EnterGlow();return true;}
            if(CaptureActive || HandsBusy) return false;
            if(ending && ReadyToLeave)return ending.Begin();
            if(!ReadyToLeave || Ended) { Toast("Repair six faults in the main mechanism first.");return false; }
            if(intro && !atCorridorEnd){exitDoor.SetOpen(true);Toast("The way out is open. Follow the corridor.",6);return true;}
            State=FactoryState.Escaped;Cursor.lockState=CursorLockMode.None;FactoryVolumeCursor.SetSystemVisible(true);
            if(sound) sound.Play("good");return true;
        }
        public void ReadBlueprint(FactoryGear gear)
        {
            if(Ended || CurrentOrder==0) return;
            if(station) station.PrintOrder(CurrentOrder);
        }
        public void PrepareTutorial(FactoryGear target)
        {
            foreach(var gear in gears)gear.SetBroken(gear==target);
            Repairs=0;faultHistory.Clear();nextFault=float.PositiveInfinity;SetOrder(0);
            CurrentOrder=target.index+1;Memorized=target;
        }
        public void StartShiftAfterTutorial(FactoryGear repaired)
        {
            Repairs=0;faultHistory.Clear();faultHistory.Add(repaired.index);nextFault=0;SetOrder(0);BreakRandomGear();
        }
        void SetOrder(int number)
        {
            CurrentOrder=number;
            Memorized=number>=1 && number<=gears.Length?gears[number-1]:null;
            if(station) station.PrintOrder(number);
        }
        public void ReceiveWorkbenchPart(FactoryRecipe recipe, Transform source = null)
        {
            HeldRecipe=recipe;HasPart=true;if(objectCarry)objectCarry.ItemReceived();
            if(carried){carried.SetActive(false);Destroy(carried);carried=null;}
            carried=new GameObject("Assembled cardboard gear in left hand");
            carried.transform.SetParent(Camera.main.transform,false);
            carried.transform.localPosition=new Vector3(-.28f,-.28f,.64f);
            carried.transform.localRotation=Quaternion.Euler(12,10,0);carried.transform.localScale=Vector3.one*.24f;
            FactoryGeometry.GearVisual(carried.transform,HeldRecipe,gearMeshes,hubMeshes,gearPaper,gearEdge,gearInk);
            carried.AddComponent<FactoryHeldGearMotion>().Initialize(this,Camera.main, source);
            if(recipe.finish>0 && finishMaterials!=null && recipe.finish<=finishMaterials.Length)
                foreach(var renderer in carried.GetComponentsInChildren<Renderer>())
                {var materials=renderer.sharedMaterials;for(int i=0;i<materials.Length;i++)if(materials[i]==gearPaper)materials[i]=finishMaterials[recipe.finish-1];renderer.sharedMaterials=materials;}
            Toast("Part collected: "+HeldRecipe+". Find the matching socket.",6);if(sound) sound.Play("good");
        }
        public bool BeginDip()
        {
            if(!HasPart || HeldRecipe.finish!=0 || DippingPart || Ended || HandsBusy) return false;
            DippingPart=true;if(carried) carried.SetActive(false);return true;
        }
        public void FinishDip(int bath)
        {
            if(!DippingPart || !HasPart || Ended) return;
            var recipe=HeldRecipe;recipe.finish=bath;HeldRecipe=recipe;DippingPart=false;
            if(carried)
            {
                carried.SetActive(true);
                foreach(var renderer in carried.GetComponentsInChildren<Renderer>())
                {
                    var materials=renderer.sharedMaterials;
                    for(int i=0;i<materials.Length;i++) if(materials[i]==gearPaper) materials[i]=finishMaterials[bath-1];
                    renderer.sharedMaterials=materials;
                }
            }
            if (itemInventory) itemInventory.RefreshHeldPreview();
            if(sound) sound.Play("good");
        }
        void CancelDip() { DippingPart=false;if(carried) carried.SetActive(true); }
        public bool TryInstall(FactoryGear gear)
        {
            if(!HasPart || !gear || !gear.broken || Ended || HandsBusy) return false;
            if(!CanInstall(gear, HeldRecipe)) return false;
            gear.SetBroken(false);HasPart=false;if(carried){carried.SetActive(false);Destroy(carried);carried=null;}
            if(intro && intro.OnRepair(gear))return true;
            CompleteRepair();
            return true;
        }
        bool CanInstall(FactoryGear gear, FactoryRecipe recipe)
        {
            if(gear.index+1==CurrentOrder && recipe.Equals(gear.recipe)) return true;
            string reason=gear.index+1!=CurrentOrder?"Tried to install a gear in the wrong socket.":
                recipe.Type!=gear.recipe.Type?"Installed the wrong gear type.":
                recipe.finish==0?"Tried to install an untreated gear.":
                "Wrong finishing liquid: "+recipe.finish+" instead of "+gear.recipe.finish+".";
            RegisterMistake(reason);
            return false;
        }
        internal bool TryCoopInstall(FactoryCoopPlayer player, FactoryGear gear)
        {
            if(Ended || !gear || !gear.broken || !player.Hand.HasPart || player.Hand.Dipping ||
                !CanInstall(gear, player.Hand.Recipe)) return false;
            gear.SetBroken(false);
            player.Hand = default;
            CompleteRepair();
            return true;
        }
        void CompleteRepair()
        {
            Repairs++;
            SetOrder(0);nextFault=0;
            // Queue the next fault as part of completing this repair, rather than relying on a later Update.
            if(Repairs<RepairGoal)BreakRandomGear();
            if(ReadyToLeave)
            {
                if(MultiplayerPrototype) Toast("Repairs complete. Head to the exit together.",6);
                else
                {
                    if(ending)ending.Begin();
                    Toast("Six repairs complete. The lunch bell will ring in a moment.",6);
                }
            }
            else Toast("Socket repaired. Repairs: "+Repairs+" / "+RepairGoal+".",6);
            if(sound) sound.Play("good");
        }
        internal void CompleteCoopExit()
        {
            if(!ReadyToLeave || Ended) return;
            State=FactoryState.Escaped;
            if(sound) sound.Play("good");
        }
        internal void ApplyCoopShift(int order, int repairs, float mistakes, float remaining, FactoryState state, string notice)
        {
            if(CurrentOrder != order)
            {
                CurrentOrder = order;
                Memorized = order > 0 && order <= gears.Length ? gears[order - 1] : null;
                for(int i = 0; i < gears.Length; i++)
                    if(gears[i] && gears[i].broken != (i == order - 1)) gears[i].SetBroken(i == order - 1);
            }
            Repairs = repairs;
            Mistakes = mistakes;
            Suspicion = 100f * mistakes / MistakeLimit;
            ShiftRemaining = remaining;
            State = state;
            Message = notice;
        }
        public void DropPart(){ReleasePart(false);}
        public void ReleasePart(bool thrown)
        {
            if (thrown && HasPart && !MultiplayerPrototype && !PlayerBlocked && !CaptureActive && ActionLens)
            {
                var target = TargetForRay(new Ray(ActionLens.position, ActionLens.forward));
                if (target && target.action == FactoryAction.PackPallet &&
                    target.GetComponentInParent<FactoryPalletAssembly>() is { } pallet && pallet.TossFromHand(this)) return;
            }
            MakeLoosePart(thrown);
        }

        internal FactoryPhysicsProp MakeLoosePart(bool thrown)
        {
            if(!HasPart || !carried || DippingPart)return null;
            HasPart=false;var loose=carried;carried=null;
            var position=loose.transform.position;var rotation=loose.transform.rotation;
            var motion=loose.GetComponent<FactoryHeldGearMotion>();if(motion){motion.enabled=false;Destroy(motion);}
            loose.transform.SetParent(transform,true);loose.transform.SetPositionAndRotation(position,rotation);
            var prop = ConfigureLooseGear(loose, HeldRecipe);
            prop.BeginCarry();
            prop.Release(thrown ? Camera.main.transform.forward * FactoryObjectCarry.ThrowSpeed(prop.Body.mass) : Vector3.zero, thrown);
            return prop;
        }

        internal FactoryPhysicsProp CreateProductionGear(Vector3 position, Quaternion rotation)
        {
            var recipe = FactoryRecipe.ForType(3, false);
            var gear = new GameObject("Finished production gear");
            gear.transform.SetParent(transform, false);
            gear.transform.SetPositionAndRotation(position, rotation);
            gear.transform.localScale = Vector3.one * .24f;
            FactoryGeometry.GearVisual(gear.transform, recipe, gearMeshes, hubMeshes, gearPaper, gearEdge, gearInk);
            return ConfigureLooseGear(gear, recipe);
        }

        static FactoryPhysicsProp ConfigureLooseGear(GameObject loose, FactoryRecipe recipe)
        {
            var bounds = CardboardArt.MeshBounds(loose.transform);
            var collider=loose.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = Vector3.Max(bounds.size, Vector3.one * .12f);
            var body=loose.AddComponent<Rigidbody>();body.mass=.65f;
            var prop=loose.AddComponent<FactoryPhysicsProp>();prop.itemName="gear";prop.workbenchPart=true;prop.recipe=recipe;
            var target=loose.AddComponent<FactoryInteractable>();target.action=FactoryAction.PhysicsProp;target.prompt="E - PICK UP GEAR";
            return prop;
        }

        internal FactoryItemInventory.Item GearForInventory()
        {
            if (!HasPart || !carried || DippingPart) return default;
            var item = carried;
            var recipe = HeldRecipe;
            return new FactoryItemInventory.Item(item.transform, () => { carried = null; HasPart = false; }, () =>
            {
                carried = item;
                HeldRecipe = recipe;
                HasPart = true;
                objectCarry.ItemReceived();
            }, () => Destroy(item));
        }
        public void Toast(string message,float seconds=4) { Message=message;MessageUntil=Time.time+seconds; }
        void RestoreCutWorkers()
        {
            foreach (var cut in GetComponentsInChildren<FactoryWorkerCut>(true)) cut.Restore();
        }
        public void Capture(FactoryDeath death)
        {
            if(Ended || CaptureActive) return;
            if(tackYard) tackYard.ReleaseHeld(false);
            var player = CardboardRunner.Player;
            if (player && player.InSewer)
            {
                player.LeaveSewer();
                if (Camera.main && Camera.main.TryGetComponent(out CardboardCamera view))
                    view.RefreshPlayerPose(0);
            }
            if(production) production.CancelPlayer();
            if (craneJob && player && craneJob.InHall(player.transform.position))
            {
                craneJob.ReturnToWorkshop(player);
                if (Camera.main && Camera.main.TryGetComponent(out CardboardCamera craneView))
                    craneView.RefreshPlayerPose(0);
            }
            Death=FactoryDeath.Press;State=FactoryState.Chased;Pretending=false;
            if(lunch) lunch.CancelCarry();
            if(workbench) workbench.EndGrip(false);
            if(station) station.EndGrip(false);CancelDip();
            if(CardboardMarker.Instance) CardboardMarker.Instance.SetDrawingMode(false,false);
            if(carried) carried.SetActive(false);
            victim.gameObject.SetActive(false);pins.gameObject.SetActive(false);buttons.gameObject.SetActive(false);
            if (PaperActions) PaperActions.CancelAll();
            RestoreCutWorkers();
            captureSequence.Begin();
            if(sound) sound.Play("alarm");
        }
        internal void SetCaptureState(FactoryState state) { State=state; }
        public void PlayCaptureSound(string clip) { if(sound) sound.Play(clip); }
        public void Restart() { FactoryMainMenu.SkipNextMenu=true;SceneManager.LoadScene(SceneManager.GetActiveScene().path); }
        void OnDestroy() { if(Instance==this) Instance=null; }
    }
}
