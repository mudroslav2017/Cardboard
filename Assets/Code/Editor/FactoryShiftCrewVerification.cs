using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    [InitializeOnLoad]
    public static class FactoryShiftCrewVerification
    {
        const string Pending = "Cardboard.VerifyShiftCrew";
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
        static Stack<IEnumerator> checks;
        static int frame = -1;

        static FactoryShiftCrewVerification() => EditorApplication.update += Tick;

        public static void RunBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/FactoryShift.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying || !CardboardRunner.Player ||
                Time.frameCount == frame || Time.time < .35f) return;
            frame = Time.frameCount;
            try
            {
                checks ??= new Stack<IEnumerator>(new[] { Verify() });
                while (checks.Count > 0)
                {
                    var check = checks.Peek();
                    if (!check.MoveNext()) checks.Pop();
                    else if (check.Current is IEnumerator wait) checks.Push(wait);
                    else return;
                }
                Debug.Log("Shift crew verified.");
                Finish(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Finish(1);
            }
        }

        static void Finish(int code)
        {
            Time.captureDeltaTime = 0f;
            SessionState.EraseBool(Pending);
            EditorApplication.Exit(code);
        }

        static IEnumerator Verify()
        {
            var game = CardboardFactoryGame.Instance;
            game.mainMenu.CloseForFilming();
            game.ResetShift();
            Time.captureDeltaTime = .04f;
            var lines = Object.FindObjectsByType<FactoryStaffedGearLine>();
            var operators = lines.SelectMany(line => line.GetComponentsInChildren<CardboardRunner>()).ToArray();
            Check(lines.Length == 2 && operators.Length == 6, "The scene has two lines with three operators each.");
            foreach (var worker in operators) CheckDrawing(worker);
            var defect = typeof(FactoryStaffedGearLine).GetField("defectChance", Internal);
            Check(lines.All(line => Mathf.Approximately((float)defect.GetValue(line), .15f)), "Each operation has a fifteen percent error chance.");
            foreach (var line in lines) defect.SetValue(line, 1f);
            Check(!game.craneJob.InHall(CardboardRunner.Player.transform.position), "The player starts outside the production hall.");
            var rejected = new HashSet<FactoryStaffedGearLine>();
            yield return Until(() =>
            {
                foreach (var line in lines)
                    if (line.GetComponentsInChildren<CardboardRunner>().Any(worker =>
                        worker.name.Contains("Roller press") && worker.puppet.localScale.z < .3f))
                        rejected.Add(line);
                return rejected.Count == lines.Length;
            }, 25f, "Both press operators ride the rollers and flatten like cardboard.");
            foreach (var line in lines) defect.SetValue(line, 0f);

            var pressWorkers = lines.Select(line => line.GetComponentsInChildren<CardboardRunner>()
                .First(worker => worker.name.Contains("Roller press"))).ToArray();
            yield return Until(() => pressWorkers.All(worker => RepairTarget(worker)), 12f,
                "Both lines wait for repairs after a visibly torn press worker.");
            Check(pressWorkers.All(worker => worker.GetComponentsInChildren<MeshRenderer>().Count(renderer =>
                renderer.name == "Torn upper cardboard" || renderer.name == "Torn lower cardboard") == 2),
                "Both torn body pieces are visible.");
            RepairThroughControls(game, pressWorkers[0], verifyMissingBlank: true);
            yield return Until(() => Output(lines[0]).Count > 0, 40f,
                "The first line delivers again after its worker is fastened.");
            Check(RepairTarget(pressWorkers[1]) && Output(lines[1]).Count == 0,
                "A separate injured worker keeps their own line stopped.");
            RepairThroughControls(game, pressWorkers[1]);

            var resetLine = typeof(FactoryStaffedGearLine).GetMethod("ResetLine", Internal);
            resetLine.Invoke(lines[0], null);
            var lathe = lines[0].GetComponentsInChildren<CardboardRunner>().First(worker => worker.name == "Lathe operator");
            yield return Until(() => lathe.GetComponentInChildren<FactoryProductionPiece>(), 35f,
                "The lathe operator receives a stencil before cutting.");
            defect.SetValue(lines[0], 1f);
            yield return Until(() => lathe.puppet.localScale.y < .8f, 18f, "The lathe winds and crumples its operator.");
            defect.SetValue(lines[0], 0f);
            yield return Until(() => RepairTarget(lathe), 10f, "The torn lathe operator stops the line.");
            Check(lathe.GetComponentsInChildren<MeshRenderer>().Any(renderer => renderer.name == "Torn lower cardboard"),
                "The wound lathe worker splits into visible paper parts.");
            RepairThroughControls(game, lathe);

            resetLine.Invoke(lines[0], null);
            var drill = lines[0].GetComponentsInChildren<CardboardRunner>().First(worker => worker.name == "Drill operator");
            yield return Until(() => drill.GetComponentInChildren<FactoryProductionPiece>(), 35f,
                "The drill operator receives a toothed blank.");
            defect.SetValue(lines[0], 1f);
            yield return Until(() => GameObject.Find("Punched cardboard hand"), 18f,
                "The quill punctures a visible cardboard hand.");
            defect.SetValue(lines[0], 0f);
            yield return Until(() => RepairTarget(drill), 10f, "The punched hand needs repair.");
            Check(RepairTarget(drill).GetComponentsInChildren<MeshFilter>().Any(item =>
                item.sharedMesh.name == "Bore through cardboard hand"), "The torn hand has a real hole in its mesh.");
            RepairThroughControls(game, drill);
            yield return Until(() => lines.All(line => Output(line).Count > 0), 50f,
                "Both lines deliver after the failures without the player in the hall.",
                () => ProductionStatus(game, lines, operators));

            var player = CardboardRunner.Player;
            Vector3 playerHome = player.transform.position;
            var press = typeof(FactoryStaffedGearLine).GetField("press", Internal).GetValue(lines[0]);
            var lookUntil = press.GetType().GetField("lookUntil", Internal);
            var nearby = lines[0].GetComponentsInChildren<CardboardRunner>().First(worker => worker.name.Contains("Roller press"));
            typeof(CardboardRunner).GetMethod("PlaceAtWorkAnchor", Internal).Invoke(player, new object[]
            {
                nearby.transform.position + lines[0].transform.right * .85f, true
            });
            yield return Until(() => (float)lookUntil.GetValue(press) > Time.time, 3f,
                "A nearby player gets a glance from the press operator.");
            typeof(CardboardRunner).GetMethod("PlaceAtWorkAnchor", Internal).Invoke(player, new object[] { playerHome, true });

            var crowd = game.lunch.diners;
            var service = game.kitchen.Service;
            FactoryProductionPiece[] held = Array.Empty<FactoryProductionPiece>();
            yield return Until(() =>
            {
                held = Object.FindObjectsByType<FactoryProductionPiece>()
                    .Where(piece => piece.GetComponentInParent<CardboardRunner>()).ToArray();
                return held.Length > 0;
            }, 25f, "Ring while a worker is carrying a part.");
            var output = lines.Select(line => Output(line).ToArray()).ToArray();
            var heldHeights = held.Select(piece => piece.transform.position.y).ToArray();
            Check(game.kitchen.Use(KitchenAction.Bell) && operators.All(crowd.Guides), "The bell calls all six operators without cooked stew.");
            Check(held.All(piece => !piece.GetComponentInParent<CardboardRunner>() && !piece.GetComponent<Rigidbody>().isKinematic),
                "The operators release their parts before heading to lunch.");
            Check(game.Mistakes == 0f && !game.kitchen.Use(KitchenAction.Bell), "The bell only registers one visit at a time and waits for a witness.");
            yield return Until(() => held.Where((piece, i) => piece.transform.position.y < heldHeights[i] - .15f).Any(),
                2f, "A released part visibly falls at the production line.");
            var atTable = typeof(FactoryLunchCrowd).GetMethod("AtTable", Internal);
            var diners = operators.Concat(crowd.workers).Where(crowd.Guides).ToArray();
            Bounds floor = service.GalleryFloor.bounds;
            yield return Until(() =>
            {
                foreach (var worker in diners)
                {
                    if ((bool)atTable.Invoke(crowd, new object[] { worker }))
                        throw new InvalidOperationException(worker.name + " sat down during an empty lunch call.");
                }
                return game.Mistakes == 1f && crowd.Returning && diners.Any(worker =>
                    floor.Contains(new Vector3(worker.transform.position.x, floor.center.y, worker.transform.position.z)));
            }, 35f, "The first arrival sees the empty counter and the crew turns back immediately.", () => Describe(crowd, operators));
            Check(lines.Zip(output, (line, gears) => Output(line).SequenceEqual(gears)).All(paused => paused),
                "Production pauses while the operators are away.");
            yield return Until(() => !crowd.Active, 17.5f, "The workers finish returning promptly after the empty call.");
            Check(game.Mistakes == 1f && service.Plated == 0, "One premature bell costs exactly one suspicion star.");
            Check(operators.All(worker => game.craneJob.InHall(worker.transform.position)), "All six operators are back in the hall.");
            var resumed = new HashSet<FactoryStaffedGearLine>();
            yield return Until(() =>
            {
                for (int i = 0; i < lines.Length; i++)
                    if (Output(lines[i]).Any(gear => !output[i].Contains(gear))) resumed.Add(lines[i]);
                return resumed.Count == lines.Length;
            }, 55f, "Both lines resume after the break.", () => ProductionStatus(game, lines, operators));
        }

        static FactoryInteractable RepairTarget(CardboardRunner worker) =>
            worker.GetComponentsInChildren<FactoryInteractable>().FirstOrDefault(target =>
                target.action == FactoryAction.WorkerRepair && target.GetComponent<Collider>().enabled);

        static void RepairThroughControls(CardboardFactoryGame game, CardboardRunner worker, bool verifyMissingBlank = false)
        {
            var player = CardboardRunner.Player;
            Vector3 home = player.transform.position;
            var move = typeof(CardboardRunner).GetMethod("PlaceAtWorkAnchor", Internal);
            var stock = (FactoryInteractable)typeof(FactoryProductionLine).GetField("stock", Internal).GetValue(game.production);
            var target = RepairTarget(worker);
            var focus = typeof(CardboardFactoryGame).GetProperty(nameof(CardboardFactoryGame.Focus));
            var stapler = Object.FindAnyObjectByType<FactoryStapler>();
            var camera = Camera.main.transform;
            var advance = typeof(FactoryStapler).GetMethod("AdvanceGrip", Internal);
            Check(target && stapler, "The worksite and the normal stapler are available.");
            move.Invoke(player, new object[] { stock.transform.position - Vector3.up, true });

            void AimAtRepair()
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    var offset = target.transform.forward * (side * 1.18f);
                    camera.SetPositionAndRotation(target.transform.position + offset, Quaternion.LookRotation(-offset));
                    Physics.SyncTransforms();
                    var found = game.TargetForRay(new Ray(camera.position, camera.forward));
                    if (found != target) continue;
                    focus.SetValue(game, found);
                    return;
                }
                throw new InvalidOperationException("The tear could not be targeted on " + worker.name);
            }

            void Staple()
            {
                game.objectCarry.TickInput(true, false);
                advance.Invoke(stapler, new object[] { camera, .40f });
                advance.Invoke(stapler, new object[] { camera, .40f });
            }

            if (verifyMissingBlank)
            {
                Check(stapler.GetComponent<FactoryPhysicsProp>().Take(game), "Pick up the existing stapler.");
                AimAtRepair();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CardboardFactorySceneBuilder.Capture("TornCardboardWorker");
                advance.Invoke(stapler, new object[] { camera, .40f });
                Staple();
                Check(RepairTarget(worker) && target.transform.childCount == 0,
                    "Stapling a bare tear leaves the line stopped.");
                game.objectCarry.Release(false);
            }

            focus.SetValue(game, stock);
            game.Interact();
            AimAtRepair();
            if (worker.name == "Drill operator" && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                CardboardFactorySceneBuilder.Capture("PuncturedCardboardHand");
            game.Interact();
            Check(target.transform.Find("Cardboard bridge") && RepairTarget(worker) && !game.HandsBusy,
                "The raw blank is consumed and the patch alone keeps the line stopped.");
            Check(stapler.GetComponent<FactoryPhysicsProp>().Take(game), "The stapler can be held after placing the patch.");
            AimAtRepair();
            advance.Invoke(stapler, new object[] { camera, .40f });
            Staple();
            Check(RepairTarget(worker) && target.transform.Find("Cardboard bridge").childCount == 3,
                "The first staple remains visible and the worker still needs the second.");
            Staple();
            Check(!RepairTarget(worker) && target.transform.Find("Cardboard bridge").childCount == 4,
                "The second staple closes the repair and leaves both staples on the worker.");
            if (worker.name == "Drill operator" && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                CardboardFactorySceneBuilder.Capture("PatchedCardboardHand");
            game.objectCarry.Release(false);
            move.Invoke(player, new object[] { home, true });
        }

        static void CheckDrawing(CardboardRunner worker)
        {
            var sheet = worker.puppet.GetComponentInChildren<CardboardDrawingSurface>();
            Check(sheet, worker.name + " has a drawing surface.");
            Vector3 home = worker.transform.position;
            worker.transform.position = new Vector3(200, 0, 200);
            try
            {
                Physics.SyncTransforms();
                var ray = new Ray(sheet.transform.TransformPoint(new Vector3(0, 1.15f, 1.2f)), -sheet.transform.forward);
                Check(CardboardDrawingSurface.RaycastForDrawing(ray, 2f, out var hit) &&
                    hit.collider.GetComponent<CardboardDrawingSurface>() == sheet,
                    worker.name + " can be targeted by the marker.");
                sheet.PaintStroke(hit.textureCoord, hit.textureCoord, Color.magenta, .08f);
                var ink = sheet.SampleDrawing(hit.textureCoord);
                Check(ink.r > .7f && ink.b > .7f && ink.g < .3f, worker.name + " receives ink on the visible sheet.");
                sheet.ClearDrawing();
            }
            finally
            {
                worker.transform.position = home;
                Physics.SyncTransforms();
            }
        }

        static List<FactoryPhysicsProp> Output(FactoryStaffedGearLine line) =>
            (List<FactoryPhysicsProp>)typeof(FactoryStaffedGearLine).GetField("output", Internal).GetValue(line);

        static string ProductionStatus(CardboardFactoryGame game, FactoryStaffedGearLine[] lines, CardboardRunner[] operators) =>
            $"menu={game.MenuActive}, intro={game.IntroBusy}, film={game.FilmActive}, capture={game.CaptureActive}\n" +
            string.Join("\n", lines.Select(line => line.name + " output=" + Output(line).Count + " " +
                string.Join(", ", line.GetComponentsInChildren<FactoryProductionPiece>().Select(piece => piece.name)))) +
            "\n" + Describe(game.lunch.diners, operators);

        static string Describe(FactoryLunchCrowd crowd, System.Collections.Generic.IEnumerable<CardboardRunner> workers) =>
            string.Join("\n", workers.Select(worker => worker.name + " " + worker.transform.position + " " + crowd.Describe(worker)));

        static IEnumerator Until(Func<bool> ready, float seconds, string message, Func<string> details = null)
        {
            float deadline = Time.time + seconds;
            while (!ready() && Time.time < deadline) yield return null;
            Check(ready(), message + (details == null || ready() ? "" : "\n" + details()));
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Debug.Log(message);
        }
    }
}
