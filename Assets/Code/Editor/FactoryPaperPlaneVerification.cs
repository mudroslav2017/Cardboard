using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    [InitializeOnLoad]
    public static class FactoryPaperPlaneVerification
    {
        const string Pending = "Cardboard.VerifyPaperPlane";
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
        static IEnumerator checks;
        static int frame = -1;
        static double started;

        static FactoryPaperPlaneVerification() => EditorApplication.update += Tick;

        public static void RunBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/FactoryShift.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying || Time.frameCount == frame) return;
            frame = Time.frameCount;
            if (started == 0) started = EditorApplication.timeSinceStartup;
            try
            {
                if (EditorApplication.timeSinceStartup - started > 35) throw new TimeoutException("Paper airplane verification stalled.");
                if (!CardboardRunner.Player || Time.time < .35f) return;
                checks ??= Verify();
                if (checks.MoveNext()) return;
                Debug.Log("Paper airplane verified.");
                Finish(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Finish(1);
            }
        }

        static void Finish(int exitCode)
        {
            Time.captureDeltaTime = 0;
            SessionState.EraseBool(Pending);
            EditorApplication.Exit(exitCode);
        }

        static void Check(bool success, string name)
        {
            if (!success) throw new InvalidOperationException(name);
            Debug.Log("PASS " + name);
        }

        static IEnumerator Verify()
        {
            var game = CardboardFactoryGame.Instance;
            game.mainMenu.CloseForFilming();
            game.ResetShift();
            // Drive the normal Update entry point from the same input buffer as the editor's virtual devices.
            game.enabled = false;
            Time.captureDeltaTime = .025f;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.EnableDevice(keyboard);
            InputSystem.EnableDevice(mouse);
            keyboard.MakeCurrent();
            mouse.MakeCurrent();

            var actions = typeof(CardboardFactoryGame).GetProperty("PaperActions", Internal).GetValue(game);
            PropertyInfo wheel = actions.GetType().GetProperty("WheelOpen", Internal);
            bool WheelOpen() => (bool)wheel.GetValue(actions);
            void KeyE(bool held)
            {
                InputSystem.QueueStateEvent(keyboard, held ? new KeyboardState(Key.E) : new KeyboardState());
                InputSystem.Update();
                keyboard.MakeCurrent();
                game.SendMessage("Update");
            }
            void Pointer(Vector2 delta)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = delta });
                InputSystem.Update();
                mouse.MakeCurrent();
                game.SendMessage("Update");
            }

            var player = CardboardRunner.Player;
            var lens = Camera.main.transform;
            VerifyPlayerVisibility(game, player, lens);
            lens.GetComponent<CardboardCamera>().enabled = false;
            player.enabled = false;
            var origin = new Vector3(200, 0, 200);
            player.transform.position = origin;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Paper airplane verification runway";
            floor.transform.SetPositionAndRotation(origin + new Vector3(0, -.10f, 4), Quaternion.identity);
            floor.transform.localScale = new Vector3(20, .20f, 24);
            floor.layer = 8;
            var stationWorker = typeof(FactorySoakedCardboard).GetProperty("StationWorker", Internal);
            var worker = game.crowd.runners.First(runner => !runner.isPlayer &&
                (!runner.TryGetComponent(out FactorySoakedCardboard soaked) || !(bool)stationWorker.GetValue(soaked)));
            typeof(CardboardRunner).GetProperty("ProductionWorker", Internal).SetValue(worker, true);
            worker.transform.SetPositionAndRotation(origin + Vector3.forward * 1.82f, Quaternion.Euler(0, 180, 0));
            worker.Pose(0, 0);
            var source = worker.puppet.GetComponentInChildren<CardboardDrawingSurface>();
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            var display = source.GetComponent<MeshRenderer>();
            var inkUv = mesh.uv[0];
            source.PaintStroke(inkUv, inkUv, Color.magenta, .055f);
            var ink = source.DrawingTexture;
            var workerCollider = worker.GetComponent<CharacterController>();
            var workerHome = worker.transform.position;
            var eye = origin + Vector3.up * 1.62f;
            lens.SetPositionAndRotation(eye, Quaternion.LookRotation(display.bounds.center - eye));
            Physics.SyncTransforms();
            yield return null;

            KeyE(true);
            yield return null;
            Check(!WheelOpen(), "Tapping E leaves the action wheel closed.");
            KeyE(false);
            while (keyboard.eKey.isPressed) yield return null;
            yield return null;
            KeyE(true);
            for (float end = Time.realtimeSinceStartup + 2f; !WheelOpen() && Time.realtimeSinceStartup < end;)
            {
                yield return null;
                game.SendMessage("Update");
            }
            Check(WheelOpen() && game.PlayerBlocked, "Holding E while aiming at a worker opens the four-slot wheel.");
            Pointer(new Vector2(70, 0));
            yield return null;
            Check(WheelOpen() && worker.puppet.gameObject.activeSelf, "Hovering an empty slot keeps the worker intact.");
            KeyE(false);
            while (keyboard.eKey.isPressed) yield return null;
            yield return null;
            Check(!WheelOpen() && !game.PlayerBlocked, "Releasing E closes the wheel and restores controls.");

            KeyE(true);
            for (float end = Time.realtimeSinceStartup + 2f; !WheelOpen() && Time.realtimeSinceStartup < end;)
            {
                yield return null;
                game.SendMessage("Update");
            }
            Check(WheelOpen(), "The wheel reopens after a new hold.");
            Pointer(new Vector2(0, 128));
            yield return null;
            Check(!WheelOpen() && game.PlayerBlocked && !workerCollider.enabled && !worker.puppet.gameObject.activeSelf,
                "Hovering the airplane starts the fold and removes the worker collider.");
            KeyE(false);
            var folding = game.transform.Find("Worker sheet being folded");
            var foldingModel = folding.GetComponent<MeshFilter>();
            var foldingMesh = foldingModel.sharedMesh;
            var foldingUv = foldingMesh.uv;
            float foldStart = Time.time;
            while (Time.time < foldStart + 1.15f) yield return null;
            Check(lens.GetComponentsInChildren<Renderer>().All(renderer => renderer.gameObject.layer != CardboardMarkerHand.HandLayer),
                "The folding animation creates no visible player hand or arm meshes.");
            Capture("PaperDartFolding");
            while (Time.time < foldStart + 1.85f) yield return null;
            var plane = Object.FindObjectsByType<FactoryPhysicsProp>().Single(prop => prop.itemName == "paper airplane");
            Check(plane && !game.PlayerBlocked, "The folded worker becomes a physical pickup.");
            Check(plane.transform == folding && foldingModel.sharedMesh == foldingMesh &&
                foldingUv.SequenceEqual(foldingMesh.uv) && plane.GetComponent<MeshRenderer>().sharedMaterial.mainTexture == ink,
                "The pickup uses the same piece of cardboard, UVs and ink that were visible during folding.");
            var dimensions = foldingMesh.bounds.size;
            Check(dimensions.x > 1.02f && dimensions.z > 1.08f &&
                foldingMesh.vertices.Where(vertex => vertex.z > .49f).All(vertex => Mathf.Abs(vertex.x) < .09f),
                "The larger silhouette has a wide wingspan and a tapered nose.");

            lens.rotation = Quaternion.LookRotation(plane.Body.worldCenterOfMass - lens.position);
            Physics.SyncTransforms();
            game.SendMessage("Update");
            Check(game.Focus && game.Focus.gameObject == plane.gameObject, "The interaction ray can target the folded airplane.");
            game.Interact();
            Check(game.objectCarry.Held == plane, "Normal game interaction picks up the airplane.");
            lens.rotation = Quaternion.Euler(-2, 0, 0);
            for (float end = Time.time + .6f; Time.time < end;) yield return null;
            Capture("PaperDartHeld");
            game.objectCarry.TickInput(throwPressed: false, putDownPressed: true);
            for (float end = Time.time + .65f; Time.time < end;) yield return null;
            Check(!game.objectCarry.Held && plane && !workerCollider.enabled, "Putting the plane down leaves it available for another pickup.");
            var airCheck = VerifyDryerFlight(game, lens, plane);
            while (airCheck.MoveNext()) yield return null;
            origin = player.transform.position;
            lens.rotation = Quaternion.LookRotation(plane.Body.worldCenterOfMass - lens.position);
            Physics.SyncTransforms();
            game.SendMessage("Update");
            game.Interact();
            Check(game.objectCarry.Held == plane, "The plane can be picked up again.");
            lens.rotation = Quaternion.Euler(-2, 0, 0);
            for (float end = Time.time + .6f; Time.time < end;) yield return null;
            Vector3 release = plane.Body.position;
            const float topHeight = .77f;
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.name = "Elevated paper airplane landing";
            platform.transform.position = origin + new Vector3(0, topHeight - .08f, 8.5f);
            platform.transform.localScale = new Vector3(8, .16f, 8.5f);
            platform.layer = 8;
            Physics.SyncTransforms();
            game.objectCarry.TickInput(throwPressed: true, putDownPressed: false);
            Check(!game.objectCarry.Held && plane.Body.linearVelocity.z > 3, "Throw input launches the plane along the aim direction.");
            for (float end = Time.time + .25f; Time.time < end;) yield return null;
            Check(plane && plane.Body.position.z > release.z + 1 && !workerCollider.enabled, "The plane glides before landing.");
            for (float end = Time.time + 5f; plane && !plane.Body.isKinematic && Time.time < end;) yield return null;
            Check(plane && plane.Body.isKinematic && plane.Body.position.y > topHeight,
                "The airplane lands on the raised surface.");
            var settled = plane.transform.position;
            var previousCenter = settled;
            float worstSlide = 0f, worstStep = 0f, handoffStep = 0f;
            for (float end = Time.time + 2.5f; plane && Time.time < end;)
            {
                yield return null;
                var center = plane ? plane.transform.position : source.transform.TransformPoint(mesh.bounds.center);
                worstSlide = Mathf.Max(worstSlide, Vector3.ProjectOnPlane(center - settled, Vector3.up).magnitude);
                float step = Vector3.Distance(center, previousCenter);
                worstStep = Mathf.Max(worstStep, step);
                if (!plane) handoffStep = step;
                previousCenter = center;
            }
            Check(!plane && worker.puppet.gameObject.activeSelf && workerCollider.enabled &&
                worker.transform.position.z > workerHome.z + 1, "The same worker unfolds near the landing point.");
            Check(worstSlide < .12f && worstStep < .26f && handoffStep < .04f && worker.transform.position.y >= topHeight,
                $"The unfolding remains on the landing surface without a position jump (slide {worstSlide:F3} m, largest frame step {worstStep:F3} m, handoff {handoffStep:F3} m).");
            typeof(CardboardRunner).GetProperty("ProductionWorker", Internal).SetValue(worker, false);
            var stood = worker.transform.position;
            for (int i = 0; i < 6; i++) yield return null;
            Check(Vector3.Distance(worker.transform.position, stood) < .12f,
                "Resuming the normal worker update keeps the elevated landing position.");
            Check(source.GetComponent<MeshFilter>().sharedMesh == mesh &&
                display.sharedMaterial.IsKeywordEnabled("_CARDBOARD_CREASES") && display.sharedMaterial.GetTexture("_CardboardCreaseMask"),
                "The worker keeps the original mesh and gains a UV crease texture.");
            Check(display.sharedMaterial.mainTexture == ink, "The crease texture preserves existing marker drawings.");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var creased = display.sharedMaterial;
                ShaderUtil.CompilePass(creased, creased.FindPass("ForwardLit"), true);
                Check(!ShaderUtil.ShaderHasError(creased.shader), "The creased character material compiles on the graphics device.");
            }
            game.ResetShift();
            Check(!display.sharedMaterial.IsKeywordEnabled("_CARDBOARD_CREASES"), "A fresh shift clears the crease marks.");
        }

        static IEnumerator VerifyDryerFlight(CardboardFactoryGame game, Transform lens, FactoryPhysicsProp plane)
        {
            var kind = typeof(FactoryWaterTool).GetField("kind", Internal);
            var dryer = Object.FindObjectsByType<FactoryWaterTool>()
                .Single(tool => (FactoryWaterTool.Kind)kind.GetValue(tool) == FactoryWaterTool.Kind.Dryer);
            var trigger = typeof(FactoryWaterTool).GetMethod("ReadTrigger", Internal);
            var grip = typeof(FactoryWaterTool).GetMethod("TickGrip", Internal);
            var carry = game.objectCarry;
            carry.enabled = false;
            var take = typeof(FactoryObjectCarry).GetMethod("TakeWaterTool", Internal);
            Check((bool)take.Invoke(carry, new object[] { dryer }), "The player can equip the dryer beside the folded airplane.");

            var body = plane.Body;
            var shape = plane.GetComponent<Collider>();
            body.rotation = Quaternion.identity;
            body.position = new Vector3(lens.position.x + .26f, .22f, lens.position.z + 2.3f);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            for (float end = Time.time + .45f; Time.time < end;) yield return null;
            lens.rotation = Quaternion.LookRotation(shape.bounds.center - lens.position);
            grip.Invoke(dryer, new object[] { .5f });
            Physics.SyncTransforms();

            var start = body.position;
            float peak = start.y;
            trigger.Invoke(dryer, new object[] { true, true });
            for (float end = Time.time + .18f; Time.time < end;)
            {
                yield return null;
                peak = Mathf.Max(peak, body.position.y);
            }
            trigger.Invoke(dryer, new object[] { false, false });
            carry.Release(false);
            carry.enabled = true;
            float jetReleaseZ = body.position.z;
            float lowestAfterRelease = float.PositiveInfinity;
            for (float end = Time.time + .34f; Time.time < end;)
            {
                yield return null;
                peak = Mathf.Max(peak, body.position.y);
                lowestAfterRelease = Mathf.Min(lowestAfterRelease, body.position.y - start.y);
            }
            float glide = body.position.z - jetReleaseZ;
            Check(glide > .74f && lowestAfterRelease > .06f && peak - start.y < .55f,
                $"After a short burst the plane continues gliding (post-jet travel {glide:F2} m, peak rise {peak - start.y:F2} m).");
            for (float end = Time.time + 1.15f; Time.time < end;) yield return null;
            float travel = body.position.z - start.z;
            Check(plane && !body.isKinematic && body.position.y < start.y + .07f && travel > 1.35f && travel < 4f,
                $"The dryer flight ends with a folded airplane on the floor ({travel:F2} m total travel).");

            var player = CardboardRunner.Player.transform;
            var step = Vector3.forward * Mathf.Max(0f, body.position.z - lens.position.z - 1.95f);
            player.position += step;
            lens.position += step;
        }

        static void VerifyPlayerVisibility(CardboardFactoryGame game, CardboardRunner player, Transform lens)
        {
            var spring = typeof(FactoryTackYard).GetMethod("Spring", Internal);
            Check((bool)spring.Invoke(game.tackYard, new object[] { player, player.transform.position - Vector3.forward }),
                "The tack launches the player.");
            Check(!player.puppet.gameObject.activeSelf, "The tack camera does not reveal the player's mesh.");
            var fall = typeof(CardboardRunner).GetProperty("TackFall", Internal).GetValue(player);
            fall.GetType().GetMethod("ResetFall", Internal).Invoke(fall, null);

            var productionType = typeof(FactoryProductionLine);
            var winding = Enum.Parse(productionType.GetNestedType("Ride", BindingFlags.NonPublic), "Winding");
            productionType.GetMethod("BeginRide", Internal).Invoke(game.production, new[] { player, winding });
            Check(!player.puppet.gameObject.activeSelf && !player.GetComponent<CharacterController>().enabled,
                "The winding animation keeps the player mesh hidden while its movement runs.");
            productionType.GetMethod("CancelPlayer", Internal).Invoke(game.production, null);

            var marker = lens.GetComponent<CardboardMarker>();
            var tools = lens.GetComponent<CardboardMarkerHand>();
            marker.SetDrawingMode(true);
            tools.RefreshPose(0f);
            Check(tools.Visible && !tools.ClothVisible, "The marker still renders in first person.");
            marker.SetErasing(true);
            tools.RefreshPose(0f);
            Check(tools.Visible && tools.ClothVisible, "The cleaning cloth still renders in first person.");
            marker.SetDrawingMode(false, false);
            tools.RefreshPose(0f);
        }

        static void Capture(string name)
        {
            if (!Environment.GetCommandLineArgs().Contains("-paperDartPreview") ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var camera = Camera.main;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(960, 600, 24);
            var screenshot = new Texture2D(960, 600, TextureFormat.RGB24, false);
            try
            {
                var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                screenshot.ReadPixels(new Rect(0, 0, 960, 600), 0, 0);
                File.WriteAllBytes("Logs/" + name + ".png", screenshot.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(screenshot);
            }
        }
    }
}
