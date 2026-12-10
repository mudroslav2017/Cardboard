using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace Cardboard
{
    public sealed class FactoryRatHunt : MonoBehaviour
    {
        public const int Quota = 10;
        public const int StrikeLimit = 3;

        public CardboardFactoryGame game;
        public FactoryRatTarget[] targets;
        public Transform grabber, basket, leftJaw, rightJaw;
        public GameObject[] basketContents;

        public int Food { get; private set; }
        public int Strikes { get; private set; }
        public bool Delivered { get; private set; }
        public bool CanGrab => ToolsAvailable && InSewer && CanStartPickup;
        public bool CanDeliver => ToolsAvailable && !InSewer && FullBasket;
        internal bool CanStartPickup => pickup.Target == 0 && Food < Quota;
        internal bool LocalCollecting => pickup.Target != 0 && (!game.MultiplayerPrototype ||
            pickup.Owner == game.CoopLocalPlayer?.Role);
        internal bool Pouring => pour.Owner != 0;
        internal bool LocalHandling => LocalCollecting || Pouring && (!game.MultiplayerPrototype ||
            pour.Owner == game.CoopLocalPlayer?.Role);
        internal FactoryCoopRatPickup Pickup => pickup;
        internal FactoryCoopRatPour Pour => pour;
        bool FullBasket => Food == Quota && !Delivered && !Pouring && pickup.Target == 0 &&
            game.kitchen && game.kitchen.RatCrate;
        bool InSewer => CardboardRunner.Player && CardboardRunner.Player.InSewer;
        bool ActiveGameplay => game && game.State == FactoryState.Working && !game.PlayerBlocked &&
            !game.IntroActive && !game.CaptureActive;
        bool ToolsAvailable => ActiveGameplay && !game.CameraOverride && !CardboardMarker.DrawingMode &&
            !game.HandsBusy && !game.HasPart && (!game.R82C4916Item || !game.R82C4916Item.Drawn) && !Delivered &&
            (!InSewer || game.SewerToolsEquipped);
        string feedback;
        float feedbackUntil, snapshotTime;
        GUIStyle counter, aim;
        Sprite ratIcon, droppingsIcon, feedbackIcon;
        FactoryCoopRatPickup pickup;
        FactoryCoopRatPour pour;
        FactoryRatPickupMotion motion;
        FactoryRatPour pourMotion;
        FactoryRatPickupMotion Motion => motion ??= new FactoryRatPickupMotion(this);
        internal FactoryRatPour PourMotion => pourMotion ??= new FactoryRatPour(game.kitchen, Motion, basket);

        void Awake() { motion = new FactoryRatPickupMotion(this); }

        public void ResetHunt()
        {
            CancelPickup();
            CancelPour();
            Food = Strikes = 0;
            Delivered = false;
            feedback = "";
            feedbackIcon = null;
            snapshotTime = 0;
            feedbackUntil = float.NegativeInfinity;
            foreach (var target in targets) target.ResetTarget();
            Motion.Rest();
            Motion.ShowContents(0);
            grabber.gameObject.SetActive(false);
            basket.gameObject.SetActive(false);
        }

        public bool TryCollect(FactoryRatTarget target) => CanGrab && BeginPickup(target, 0);

        internal bool TryCollectCoop(FactoryRatTarget target, int owner) =>
            game.State == FactoryState.Working && CanStartPickup && BeginPickup(target, owner);

        bool BeginPickup(FactoryRatTarget target, int owner)
        {
            if (!target || !target.Available) return false;
            int index = System.Array.IndexOf(targets, target);
            if (index < 0) return false;
            var source = target.VisualRoot;
            target.Reserved = true;
            snapshotTime = 0;
            pickup = new FactoryCoopRatPickup
            {
                Owner = owner, Target = index + 1, BasketSlot = Food,
                Source = new FactoryCoopPose { Position = source.position, Rotation = source.rotation }
            };
            return true;
        }

        internal void AdvancePickup(float dt, bool active)
        {
            if (pickup.Target == 0) return;
            if (!active)
            {
                CancelPickup();
                return;
            }

            var target = targets[pickup.Target - 1];
            float previous = pickup.Elapsed;
            pickup.Elapsed += dt;
            if (previous < FactoryRatPickupMotion.GripTime && pickup.Elapsed >= FactoryRatPickupMotion.GripTime)
                target.gameObject.SetActive(false);
            if (previous < FactoryRatPickupMotion.LandTime && pickup.Elapsed >= FactoryRatPickupMotion.LandTime)
                FinishPickup(target);
            if (pickup.Elapsed >= FactoryRatPickupMotion.EndTime) CancelPickup();
        }

        internal void CancelPickup()
        {
            if (pickup.Target == 0) return;
            var target = targets[pickup.Target - 1];
            if (target && target.Reserved)
            {
                target.Reserved = false;
                target.gameObject.SetActive(true);
            }
            pickup = default;
            motion?.ClearPayload();
        }

        void OnDisable()
        {
            CancelPickup();
            CancelPour();
        }

        void FinishPickup(FactoryRatTarget target)
        {
            target.Reserved = false;
            target.Remove();
            if (target.food == FactoryRatFood.LiveRat)
            {
                Food++;
                Motion.ShowContents(Food);
                game.PlayCaptureSound("good");
                SetFeedback(Food == Quota ? "Quota filled. Empty the basket into the kitchen crate." : "Live rat caught.");
            }
            else
            {
                Strikes++;
                bool rotten = target.food == FactoryRatFood.RottenRat;
                var icon = FactoryItemIcons.Load(rotten ? "RottenRat" : "Droppings");
                if (Strikes == StrikeLimit)
                {
                    Strikes = 0;
                    string reason = $"{StrikeLimit}/{StrikeLimit} sewer strikes. +1 suspicion.";
                    SetFeedback(reason, icon);
                    game.RegisterMistake(reason);
                    return;
                }

                string item = rotten ? "Rotten rat" : "Droppings";
                SetFeedback(item + " swallowed. Strike " + Strikes + " / " + StrikeLimit + ".", icon);
                game.PlayCaptureSound("wrong");
            }
        }

        public bool Deliver()
        {
            return CanDeliver && BeginPour(1, new Pose(basket.position, basket.rotation));
        }

        internal bool DeliverCoop(int role, Ray aim)
        {
            if (game.State != FactoryState.Working || !FullBasket) return false;
            Pose source = game.CoopLocalPlayer?.Role == role && basket.gameObject.activeSelf
                ? new Pose(basket.position, basket.rotation)
                : Motion.BasketHome(new Pose(aim.origin, Quaternion.LookRotation(aim.direction, Vector3.up)));
            return BeginPour(role, source);
        }

        bool BeginPour(int owner, Pose source)
        {
            snapshotTime = 0;
            pour = new FactoryCoopRatPour
            {
                Owner = owner,
                Source = new FactoryCoopPose { Position = source.position, Rotation = source.rotation }
            };
            feedbackUntil = float.NegativeInfinity;
            return true;
        }

        internal void AdvancePour(float dt, bool active)
        {
            if (!Pouring) return;
            if (!active)
            {
                CancelPour();
                return;
            }
            pour.Elapsed += dt;
            if (pour.Elapsed < FactoryRatPour.EndTime) return;
            pour = default;
            Delivered = true;
            game.kitchen.ReceiveRats(Food);
            Motion.ShowContents(0);
            pourMotion?.Clear();
            game.PlayCaptureSound("good");
            SetFeedback("The kitchen received all 10 rats.");
        }

        void CancelPour()
        {
            if (!Pouring) return;
            pour = default;
            pourMotion?.Clear();
            if (game && game.kitchen) game.kitchen.ShowCrateRats(game.kitchen.RatStock);
        }

        void SetFeedback(string message, Sprite icon = null)
        {
            feedback = message;
            feedbackIcon = icon;
            feedbackUntil = Time.time + 4f;
        }

        void LateUpdate()
        {
            if (!game.MultiplayerPrototype)
            {
                AdvancePickup(Time.deltaTime, ToolsAvailable && InSewer);
                AdvancePour(Time.deltaTime, ActiveGameplay && !InSewer);
                Tick(Time.deltaTime);
            }
            PresentTools(Time.deltaTime);
        }

        internal void PresentTools(float dt = 0)
        {
            bool showTools = ToolsAvailable;
            grabber.gameObject.SetActive(showTools && InSewer);
            basket.gameObject.SetActive(showTools && !Pouring && (InSewer || Food == Quota));
            float preview = snapshotTime > 0 ? Mathf.Clamp(Time.time - snapshotTime, 0, .1f) : 0;
            if (Pouring)
            {
                PourMotion.Present(pour, pour.Elapsed + preview);
                Motion.Rest();
                return;
            }
            if (!grabber.gameObject.activeSelf && !basket.gameObject.activeSelf)
            {
                Motion.Rest();
                return;
            }

            if (LocalCollecting)
            {
                float elapsed = pickup.Elapsed + preview;
                if (pickup.Elapsed < FactoryRatPickupMotion.GripTime)
                    elapsed = Mathf.Min(elapsed, FactoryRatPickupMotion.GripTime - .0001f);
                else if (pickup.Elapsed < FactoryRatPickupMotion.LandTime)
                    elapsed = Mathf.Min(elapsed, FactoryRatPickupMotion.LandTime - .0001f);
                Motion.Present(targets[pickup.Target - 1], pickup, elapsed);
                return;
            }
            Motion.Rest(dt);
        }

        internal Transform PickupVisual => motion?.Payload;

        public void Tick(float dt)
        {
            if (!ActiveGameplay || !InSewer) return;
            foreach (var target in targets) target.Tick(dt, CardboardRunner.Player.transform.position);
        }

        internal void TickCoop(float dt, Vector3 position)
        {
            if (game.State != FactoryState.Working || Delivered) return;
            foreach (var target in targets) target.Tick(dt, position);
        }

        internal void ApplyCoopProgress(int food, int strikes, bool delivered, FactoryCoopRatPickup current,
            FactoryCoopRatPour currentPour = default)
        {
            if (pickup.Target != current.Target) motion?.ClearPayload();
            if (Pouring && currentPour.Owner == 0) CancelPour();
            pickup = current;
            pour = currentPour;
            snapshotTime = Time.time;
            Food = food;
            Strikes = strikes;
            Delivered = delivered;
            Motion.ShowContents(Delivered ? 0 : Food);
        }

        void OnGUI()
        {
            if (!game || (game.MultiplayerPrototype ? game.CoopInputBlocked : game.MenuActive) ||
                game.Ended || game.FilmActive || game.CameraOverride || game.CaptureActive) return;
            bool showingFeedback = Time.time < feedbackUntil &&
                (game.MultiplayerPrototype || !InSewer || feedbackIcon || Food == Quota);
            var focus = game.Focus;
            bool atHatch = focus && focus.action == FactoryAction.SewerAccess;
            bool showTask = InSewer;
            bool showAim = !CardboardMarker.DrawingMode && (!game.R82C4916Item || !game.R82C4916Item.Drawn) &&
                (InSewer && game.SewerToolsEquipped || atHatch || CanDeliver && focus &&
                focus.action == FactoryAction.RatDelivery);
            if (!showTask && !showAim && !showingFeedback) return;

            aim ??= Style(16, FontStyle.Bold, TextAnchor.MiddleCenter);
            float scale = Mathf.Min(Screen.width / 1080f, Screen.height / 660f);
            if (scale <= 0) return;
            var matrix = GUI.matrix;
            var color = GUI.color;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            float width = Screen.width / scale, height = Screen.height / scale;
            if (showTask)
            {
                counter ??= Style(22, FontStyle.Bold, TextAnchor.MiddleLeft);
                if (!ratIcon) ratIcon = FactoryItemIcons.Load("Rat");
                if (!droppingsIcon) droppingsIcon = FactoryItemIcons.Load("Droppings");
                float top = Mathf.Max(height * .125f, game.MultiplayerPrototype ? 158f / scale : 0f);
                DrawCounter(new Rect(22, top, 113, 48), ratIcon, $"{Food}/{Quota}");
                DrawCounter(new Rect(143, top, 96, 48), droppingsIcon, $"{Strikes}/{StrikeLimit}");
            }
            if (showAim)
            {
                GUI.Label(new Rect(width / 2 - 12, height / 2 - 12, 24, 24), "+", aim);
                string prompt = game.FocusPrompt;
                if (!string.IsNullOrEmpty(prompt))
                {
                    var label = new Rect(width / 2 - 185, height / 2 + 22, 370, 32);
                    Panel(label);
                    GUI.Label(label, prompt, aim);
                }
            }
            if (showingFeedback)
            {
                var label = new Rect(width / 2 - 220, height - 93, 440, 37);
                Panel(label);
                if (feedbackIcon)
                {
                    GUI.DrawTexture(new Rect(label.x + 12, label.y + 2, 33, 33), feedbackIcon.texture, ScaleMode.ScaleToFit);
                    label.xMin += 45;
                }
                GUI.Label(label, feedback, aim);
            }
            GUI.matrix = matrix;
            GUI.color = color;
        }

        void DrawCounter(Rect panel, Sprite icon, string value)
        {
            Panel(panel);
            if (icon)
                GUI.DrawTexture(new Rect(panel.x + 6, panel.y + 2, 44, 44), icon.texture, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(panel.x + 51, panel.y, panel.width - 51, panel.height), value, counter);
        }

        static GUIStyle Style(int size, FontStyle weight, TextAnchor align)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = CardboardTypography.DefaultFont, fontSize = size, fontStyle = weight, alignment = align
            };
            style.normal.textColor = new Color(.99f, .91f, .76f);
            return style;
        }

        static void Panel(Rect rect)
        {
            GUI.color = new Color(.09f, .12f, .11f, .94f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
