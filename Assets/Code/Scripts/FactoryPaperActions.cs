using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardboard
{
    [DisallowMultipleComponent]
    internal sealed class FactoryPaperActions : MonoBehaviour
    {
        internal const float Reach = 2.45f;
        const float HoldTime = .22f;
        const float WheelRadius = 138f;
        const float InnerRadius = 38f;
        readonly List<FactoryPaperFold> folds = new();
        readonly Dictionary<CardboardDrawingSurface, Texture2D> markedSheets = new();
        CardboardFactoryGame game;
        CardboardRunner candidate, pending;
        FactoryPaperFold folding;
        float openedAt;
        bool heldLastFrame;
        Vector2 pointer;
        Texture2D sector, planeIcon;
        GUIStyle label, prompt;

        internal bool WheelOpen { get; private set; }
        internal bool Blocking => WheelOpen || folding != null;
        bool PlaneFocused => game.Focus && game.Focus.GetComponent<FactoryPaperPlane>();
        bool PlaneHeld => game.objectCarry && game.objectCarry.Held &&
            game.objectCarry.Held.GetComponent<FactoryPaperPlane>();
        internal bool Showing => candidate || Blocking || PlaneHeld || PlaneFocused;

        void Awake() => game = GetComponent<CardboardFactoryGame>();

        bool Available => !game.MultiplayerPrototype && !game.MenuActive && !game.FilmActive &&
            !game.IntroActive && !game.EndingBusy && !game.CaptureActive && !game.Ended &&
            !game.ActivityBlocksPlayer && !game.RatActionActive && !CardboardMarker.DrawingMode &&
            (!game.craneJob || !game.craneJob.HoldsPlayer);

        bool CanFold(CardboardRunner worker)
        {
            if (!worker || worker.isPlayer || !worker.isActiveAndEnabled || !worker.puppet ||
                worker.IsDetached || worker.IsTackDown || worker.Injured || game.HandsBusy || game.HasPart ||
                !game.objectCarry || !game.ActionLens ||
                (game.kitchen && game.kitchen.UsingCookingTools)) return false;
            var wet = worker.GetComponent<FactorySoakedCardboard>();
            var reaction = worker.GetComponent<FactoryWorkerImpact>();
            return (!wet || !wet.IsWet) && (!reaction || !reaction.Reacting);
        }

        internal bool ReadInput(Keyboard keyboard, CardboardRunner worker)
        {
            candidate = null;
            bool held = keyboard != null && keyboard.eKey.isPressed;
            bool pressed = held && !heldLastFrame;
            heldLastFrame = held;
            if (!Available || keyboard == null)
            {
                CloseWheel();
                return false;
            }
            if (folding != null) return true;
            if (CanFold(worker)) candidate = worker;
            if (!held)
            {
                bool wasSelecting = pending;
                CloseWheel();
                return wasSelecting;
            }
            if (pressed && candidate)
            {
                pending = candidate;
                openedAt = Time.unscaledTime;
            }
            if (!pending) return false;
            if (!CanFold(pending) || (!WheelOpen && candidate != pending))
            {
                CloseWheel();
                return true;
            }
            if (!WheelOpen)
            {
                if (Time.unscaledTime - openedAt < HoldTime) return true;
                WheelOpen = true;
                pointer = Vector2.zero;
                CardboardWebMouse.ReadDelta();
                return true;
            }

            var delta = CardboardWebMouse.ReadDelta();
            pointer = Vector2.ClampMagnitude(pointer + delta / ScreenScale, WheelRadius - 9f);
            if (!PlaneSector(pointer)) return true;

            var target = pending;
            CloseWheel();
            var fold = FactoryPaperFold.Begin(this, game, target);
            if (fold != null)
            {
                folding = fold;
                folds.Add(fold);
            }
            return true;
        }

        internal static bool PlaneSector(Vector2 offset) =>
            offset.sqrMagnitude >= InnerRadius * InnerRadius && offset.y > Mathf.Abs(offset.x) * 1.08f;

        static float ScreenScale => Mathf.Max(.1f, Mathf.Min(Screen.width / 1280f, Screen.height / 720f));

        void CloseWheel()
        {
            pending = null;
            WheelOpen = false;
        }

        void Update()
        {
            if (!Available)
            {
                candidate = null;
                CloseWheel();
                if (folding != null)
                {
                    folding.Cancel();
                    folds.Remove(folding);
                    folding = null;
                }
            }
            if (folding != null && folding.TickFold(Time.deltaTime)) folding = null;
            for (int i = folds.Count - 1; i >= 0; i--)
                if (folds[i].TickUnfold(Time.deltaTime)) folds.RemoveAt(i);
        }

        internal void MarkFold(CardboardDrawingSurface sheet, Mesh flatMesh)
        {
            if (!sheet || markedSheets.ContainsKey(sheet)) return;
            var mask = FactoryPaperCreases.Bake(flatMesh);
            markedSheets.Add(sheet, mask);
            sheet.SetFoldCreases(mask);
        }

        internal void CancelAll()
        {
            CloseWheel();
            candidate = null;
            folding = null;
            foreach (var fold in folds) fold.Cancel();
            folds.Clear();
        }

        internal void ResetShift()
        {
            foreach (var (sheet, texture) in markedSheets)
            {
                if (sheet) sheet.SetFoldCreases(null);
                Destroy(texture);
            }
            markedSheets.Clear();
        }

        void OnDisable()
        {
            if (!game || CardboardCamera.IsQuitting) return;
            CancelAll();
            ResetShift();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) CloseWheel();
        }

        void OnDestroy()
        {
            if (sector) Destroy(sector);
            if (planeIcon) Destroy(planeIcon);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !Showing || game.MenuActive ||
                game.FilmActive || game.CaptureActive || game.Ended) return;
            label ??= new GUIStyle
            {
                font = CardboardTypography.DefaultFont, fontSize = 14, fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter, normal = { textColor = CardboardArt.Hex("F1E6CE") }
            };
            prompt ??= new GUIStyle(label) { fontSize = 16 };
            var matrix = GUI.matrix;
            float scale = ScreenScale;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f, Screen.height * .5f), Quaternion.identity, Vector3.one * scale);
            if (WheelOpen) DrawWheel();
            else if (!Blocking)
            {
                string text = PlaneHeld ? "LMB  THROW   /   RMB  PUT DOWN" :
                    PlaneFocused ? "E  PICK UP PAPER PLANE" : "HOLD E  WORKER ACTIONS";
                if (candidate || PlaneFocused)
                    Tint(new Rect(-2, -2, 4, 4), Texture2D.whiteTexture, CardboardArt.Hex("F1E6CE"));
                Tint(new Rect(-148, 29, 296, 34), Texture2D.whiteTexture, new Color(.07f, .14f, .12f, .91f));
                GUI.Label(new Rect(-148, 29, 296, 34), text, prompt);
            }
            GUI.matrix = matrix;
        }

        void DrawWheel()
        {
            if (!sector)
            {
                sector = MakeWheelTexture(false);
                planeIcon = MakeWheelTexture(true);
            }
            var matrix = GUI.matrix;
            for (int i = 0; i < 4; i++)
            {
                GUI.matrix = matrix * Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90 * i));
                Tint(new Rect(-WheelRadius, -WheelRadius, WheelRadius * 2, WheelRadius * 2), sector,
                    i == 0 ? CardboardArt.Hex("C39250") : CardboardArt.Hex("53574B"));
            }
            GUI.matrix = matrix;
            Tint(new Rect(-24, -120, 48, 48), planeIcon, CardboardArt.Hex("FFF2D6"));
            GUI.Label(new Rect(-67, -76, 134, 27), "PAPER PLANE", label);
            Tint(new Rect(pointer.x - 3, -pointer.y - 3, 6, 6), Texture2D.whiteTexture, CardboardArt.Hex("FFF2D6"));
        }

        static void Tint(Rect rect, Texture2D texture, Color tint)
        {
            var previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(rect, texture);
            GUI.color = previous;
        }

        static Texture2D MakeWheelTexture(bool icon)
        {
            int size = icon ? 96 : 320;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) / size, (y + .5f) / size) * 2f - Vector2.one;
                if (icon)
                {
                    // The silhouette is a swept dart with a darker center fold.
                    bool wing = p.y < .80f - Mathf.Abs(p.x) * 1.62f && p.y > -.27f - Mathf.Abs(p.x) * .44f;
                    bool keel = Mathf.Abs(p.x) < .14f + p.y * .08f && p.y > -.64f && p.y < .55f;
                    byte shade = p.x < 0f ? (byte)219 : (byte)255;
                    pixels[y * size + x] = new Color32(shade, shade, shade, (byte)(wing || keel ? 255 : 0));
                    continue;
                }
                p *= WheelRadius;
                float radius = p.magnitude;
                float edge = Mathf.Min(Mathf.Min(WheelRadius - radius, radius - InnerRadius),
                    (p.y - Mathf.Abs(p.x)) * .707f - 3f);
                float grain = Mathf.PerlinNoise(x * .19f, y * .19f);
                byte value = (byte)(edge < 1.8f ? 244 : 182 + 33 * grain);
                pixels[y * size + x] = new Color32(value, value, value, (byte)(242 * Mathf.Clamp01(edge)));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
