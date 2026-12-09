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
            var intactSheets = operators.ToDictionary(worker => worker,
                worker => worker.puppet.GetComponentInChildren<MeshFilter>().sharedMesh);
            foreach (var worker in operators) CheckDrawing(worker);
            var defect = typeof(FactoryStaffedGearLine).GetField("defectChance", Internal);
            var chance = typeof(FactoryStaffedGearLine).GetProperty("CurrentDefectChance", Internal);
            var resetLine = typeof(FactoryStaffedGearLine).GetMethod("ResetLine", Internal);
            var defectTime = typeof(FactoryCraneJob).GetField("staffedDefectTime", Internal);
            var tickDefects = typeof(FactoryCraneJob).GetMethod("TickStaffedDefects", Internal);
            float Chance(FactoryStaffedGearLine line) => (float)chance.GetValue(line);
            void Accumulate(float elapsed) => tickDefects.Invoke(game.craneJob, new object[] { elapsed });
            void ForceDefect(FactoryStaffedGearLine line)
            {
                defect.SetValue(line, 1f);
                defectTime.SetValue(game.craneJob, 120f);
            }

            Check(lines.All(line => Chance(line) == 0f), "Both lines begin the shift with zero chance of a mistake.");
            Accumulate(60f);
            Check(lines.All(line => Mathf.Approximately(Chance(line), .075f)), "Both lines share a chance of 7.5 percent after one minute.");
            Accumulate(60f);
            Check(lines.All(line => Mathf.Approximately(Chance(line), .15f)), "Two minutes of work raise the chance to 15 percent.");
            Accumulate(60f);
            Check(lines.All(line => Mathf.Approximately(Chance(line), .15f)), "The shared chance caps at 15 percent.");

            Check(!game.craneJob.InHall(CardboardRunner.Player.transform.position), "The player starts outside the production hall.");
            var pressWorkers = lines.Select(line => line.GetComponentsInChildren<CardboardRunner>()
                .First(worker => worker.name.Contains("Roller press"))).ToArray();
            defect.SetValue(lines[1], 0f);
            ForceDefect(lines[0]);
            yield return Until(() => pressWorkers[0].puppet.localScale.z < .3f, 25f,
                "The first press operator rides the rollers and flattens like cardboard.");
            defect.SetValue(lines[0], .15f);
            defect.SetValue(lines[1], .15f);
            Check(lines.All(line => Chance(line) == 0f), "A mistake on either line immediately resets the chance for the whole crew.");
            Accumulate(120f);
            Check(lines.All(line => Chance(line) == 0f), "The chance stays at zero while an accident is unresolved.");
            defect.SetValue(lines[0], 0f);

            resetLine.Invoke(lines[1], null);
            yield return null;
            ForceDefect(lines[1]);
            yield return Until(() => pressWorkers[1].puppet.localScale.z < .3f, 25f,
                "The second press operator rides the rollers and flattens like cardboard.");
            defect.SetValue(lines[1], 0f);

            yield return Until(() => pressWorkers.All(worker => RepairTarget(worker)), 12f,
                "Both lines wait for repairs after a visibly torn press worker.");
            foreach (var worker in pressWorkers) CheckFallenCardboard(worker, intactSheets[worker], tornSide: 1f);
            yield return CheckLandsByMachine(lines[0], pressWorkers[0], "OutfeedEnd", displace: true);
            yield return RepairThroughControls(game, lines[0], pressWorkers[0], verifyMissingBlank: true);
            yield return Until(() => Output(lines[0]).Count > 0, 40f,
                "The first line delivers again after its worker is fastened.");
            Check(RepairTarget(pressWorkers[1]) && Output(lines[1]).Count == 0,
                "A separate injured worker keeps their own line stopped.");
            yield return CheckLandsByMachine(lines[1], pressWorkers[1], "OutfeedEnd");
            yield return RepairThroughControls(game, lines[1], pressWorkers[1]);
            yield return Until(() => (float)defectTime.GetValue(game.craneJob) > .25f, 2f,
                "The shared clock starts increasing again once repairs are complete.");

            resetLine.Invoke(lines[0], null);
            yield return null;
            var lathe = lines[0].GetComponentsInChildren<CardboardRunner>().First(worker => worker.name == "Lathe operator");
            yield return Until(() => lathe.GetComponentInChildren<FactoryProductionPiece>(), 35f,
                "The lathe operator receives a stencil before cutting.");
            ForceDefect(lines[0]);
            yield return Until(() => lathe.puppet.localScale.y < .8f, 18f, "The lathe winds and crumples its operator.");
            defect.SetValue(lines[0], 0f);
            yield return Until(() => RepairTarget(lathe), 10f, "The torn lathe operator stops the line.");
            CheckFallenCardboard(lathe, intactSheets[lathe], tornSide: -1f);
            yield return CheckTumble(lathe);
            yield return CheckLandsByMachine(lines[0], lathe, "LatheSocket");
            yield return RepairThroughControls(game, lines[0], lathe);

            resetLine.Invoke(lines[0], null);
            yield return null;
            var drill = lines[0].GetComponentsInChildren<CardboardRunner>().First(worker => worker.name == "Drill operator");
            yield return Until(() => drill.GetComponentInChildren<FactoryProductionPiece>(), 35f,
                "The drill operator receives a toothed blank.");
            ForceDefect(lines[0]);
            yield return Until(() => drill.puppet.GetComponentInChildren<MeshFilter>().sharedMesh.name.Contains("folding paper"),
                18f, "The drill operator actually bends underneath the quill.");
            defect.SetValue(lines[0], 0f);
            yield return Until(() => drill.puppet.GetComponentInChildren<MeshFilter>().sharedMesh.name ==
                "Cardboard with a connected tear (folding paper)", 5f, "The opening appears while the operator is bent under the quill.");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var camera = Camera.main.transform;
                var pose = new Pose(camera.position, camera.rotation);
                var machine = typeof(FactoryStaffedGearLine).GetField("models", Internal).GetValue(lines[0]);
                var fixture = (Transform)machine.GetType().GetProperty("DrillSocket").GetValue(machine);
                var look = fixture.position + Vector3.up * .32f;
                Vector3 side = lines[0].transform.right * 2.45f + lines[0].transform.forward * 1.7f + Vector3.up * .58f;
                camera.SetPositionAndRotation(look + side, Quaternion.LookRotation(-side));
                CardboardFactorySceneBuilder.Capture("CardboardBendingAtDrill");
                camera.SetPositionAndRotation(pose.position, pose.rotation);
            }
            yield return Until(() => RepairTarget(drill), 10f, "The drilled worker stands back up and becomes a physics prop.");
            CheckFallenCardboard(drill, intactSheets[drill]);
            var headTarget = RepairTarget(drill);
            var sheet = drill.puppet.GetComponentInChildren<MeshFilter>();
            Check(headTarget.transform.localPosition.y > sheet.sharedMesh.bounds.size.y * .75f,
                "The drill leaves the opening in the head.");
            yield return CheckTumble(drill);
            yield return CheckLandsByMachine(lines[0], drill, "DrillSocket");
            yield return RepairThroughControls(game, lines[0], drill);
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

        static FactoryInteractable RepairTarget(CardboardRunner worker)
        {
            var repair = (Component)typeof(CardboardRunner).GetProperty("Repair", Internal).GetValue(worker);
            return repair && repair.GetComponent<Collider>().enabled ? repair.GetComponent<FactoryInteractable>() : null;
        }

        static void CheckFallenCardboard(CardboardRunner worker, Mesh intact, float tornSide = 0f)
        {
            var target = RepairTarget(worker);
            var body = target.GetComponentInParent<Rigidbody>();
            Check(body && !body.isKinematic && body.useGravity && body.GetComponentsInChildren<Rigidbody>().Length == 1 &&
                !worker.GetComponent<CharacterController>().enabled, "One Rigidbody drives the whole damaged worker.");
            var mesh = worker.puppet.GetComponentInChildren<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(0);
            Vector2 point = target.transform.localPosition;
            Check(CoversPaper(intact.vertices, intact.GetTriangles(0), point) &&
                !CoversPaper(vertices, triangles, point) && mesh.GetIndexCount(mesh.subMeshCount - 1) > 0,
                $"{worker.name} has a real cut with exposed corrugation.");

            bool PaperOnSide(float side) => Enumerable.Range(1, 24).Any(step =>
                CoversPaper(vertices, triangles, point + Vector2.right * side * (intact.bounds.size.x * step / 24f)));

            if (tornSide == 0f)
            {
                Check(PaperOnSide(-1f) && PaperOnSide(1f), "Cardboard borders both sides of the drilled hole.");
                return;
            }

            var bridge = new Vector2(intact.bounds.center.x, point.y);
            Check(!PaperOnSide(tornSide) && CoversPaper(vertices, triangles, bridge),
                $"{worker.name}'s tear opens at the outside edge and stops before cutting through the body.");
        }

        static bool CoversPaper(Vector3[] vertices, int[] triangles, Vector2 point)
        {
            float Side(Vector2 a, Vector2 b, Vector2 at) => (b.x - a.x) * (at.y - a.y) - (b.y - a.y) * (at.x - a.x);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector2 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                float area = Side(a, b, c);
                if (Mathf.Abs(area) < 1e-8f) continue;
                if (Side(a, b, point) / area >= -.0001f && Side(b, c, point) / area >= -.0001f &&
                    Side(c, a, point) / area >= -.0001f) return true;
            }
            return false;
        }

        static IEnumerator CheckTumble(CardboardRunner worker)
        {
            var body = RepairTarget(worker).GetComponentInParent<Rigidbody>();
            var origin = new Pose(body.position, body.rotation);
            yield return Until(() => Vector3.Distance(origin.position, body.position) > .12f &&
                Quaternion.Angle(origin.rotation, body.rotation) > 7f, 1.2f,
                "The released cardboard worker moves and tumbles under physics.");
        }

        static IEnumerator CheckLandsByMachine(FactoryStaffedGearLine line, CardboardRunner worker, string station, bool displace = false)
        {
            var target = RepairTarget(worker);
            var body = target.GetComponentInParent<Rigidbody>();
            var models = typeof(FactoryStaffedGearLine).GetField("models", Internal).GetValue(line);
            var machine = (Transform)models.GetType().GetProperty(station).GetValue(models);
            float machineZ = line.transform.InverseTransformPoint(machine.position).z;
            bool ByMachine()
            {
                if (!target || !target.gameObject.activeInHierarchy || !body || body.isKinematic) return false;
                var location = line.transform.InverseTransformPoint(body.position);
                return location.y >= 0f && location.y < .42f && location.x > 1.8f &&
                    location.x < 4f && Mathf.Abs(location.z - machineZ) < 1.7f;
            }

            float settleBy = Time.time + 2.25f;
            yield return Until(() => Time.time >= settleBy && ByMachine(), 3.2f,
                $"{worker.name} stays on the deck beside {station} with the repair target.");
            if (!displace) yield break;

            body.position += line.transform.right * 5f - Vector3.up;
            yield return Until(ByMachine, 1f, "A worker pushed off the deck is restored beside their own machine.");
        }

        static IEnumerator RepairThroughControls(CardboardFactoryGame game, FactoryStaffedGearLine line,
            CardboardRunner worker, bool verifyMissingBlank = false)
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
            var clickBlank = typeof(FactoryProductionLine).GetMethod("TickHeldPiece", Internal);
            var accident = typeof(FactoryStaffedGearLine).GetField("accidentOperator", Internal);
            Check(target && stapler, "The worksite and the normal stapler are available.");
            move.Invoke(player, new object[] { stock.transform.position - Vector3.up, true });

            Ray AimAtRepair(Vector2 localPoint, float side = 0f)
            {
                var hits = new List<string>();
                Vector3 point = target.transform.TransformPoint(localPoint);
                foreach (Vector3 offset in new[] { target.transform.forward * 1.18f, -target.transform.forward * 1.18f,
                    Vector3.up * 1.18f, Vector3.up * .9f + Vector3.right * .8f })
                {
                    if (side != 0f && Vector3.Dot(offset, target.transform.forward) * side < .2f) continue;
                    camera.SetPositionAndRotation(point + offset, Quaternion.LookRotation(-offset, target.transform.up));
                    Physics.SyncTransforms();
                    var ray = new Ray(camera.position, camera.forward);
                    var found = game.TargetForRay(ray);
                    if (found != target)
                    {
                        if (Physics.Raycast(ray, out var hit, 3.5f, ~(1 << 9), QueryTriggerInteraction.Collide))
                            hits.Add(hit.collider.name);
                        continue;
                    }
                    focus.SetValue(game, found);
                    return ray;
                }
                throw new InvalidOperationException($"Could not aim at {worker.name} at {target.transform.position}. Hits: {string.Join(", ", hits)}");
            }

            void Staple()
            {
                game.objectCarry.TickInput(true, false);
                advance.Invoke(stapler, new object[] { camera, .40f });
                advance.Invoke(stapler, new object[] { camera, .40f });
            }

            void DragBlank(Ray ray, bool pressed, bool held, bool cancel = false) =>
                clickBlank.Invoke(game.production, new object[] { ray, pressed, held, cancel });

            if (verifyMissingBlank)
            {
                Check(stapler.GetComponent<FactoryPhysicsProp>().Take(game), "Pick up the existing stapler.");
                AimAtRepair(Vector2.zero);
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
            var start = new Vector2(-.04f, -.225f);
            var end = new Vector2(.055f, .218f);
            var initialAim = AimAtRepair(start);
            float patchSide = Mathf.Sign(target.transform.InverseTransformPoint(initialAim.origin).z);
            if (worker.name == "Drill operator" && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                CardboardFactorySceneBuilder.Capture("PuncturedCardboardHead");
            if (verifyMissingBlank)
            {
                game.Interact();
                Check(!target.transform.Find("Cardboard bridge") && game.HandsBusy, "E does not place an automatic patch.");
                DragBlank(initialAim, pressed: true, held: true);
                DragBlank(initialAim, pressed: false, held: false);
                Check(game.HandsBusy && RepairTarget(worker), "Releasing on the first point leaves the blank in hand.");
                DragBlank(initialAim, pressed: true, held: true);
                DragBlank(initialAim, pressed: false, held: true, cancel: true);
                Check(game.HandsBusy && RepairTarget(worker), "RMB cancels placement without losing the blank.");
            }

            DragBlank(initialAim, pressed: true, held: true);
            var patch = Enumerable.Range(0, target.transform.childCount).Select(target.transform.GetChild)
                .FirstOrDefault(child => child.name == "Cardboard bridge" && child.gameObject.activeSelf);
            Check(patch && game.HandsBusy, "Holding LMB starts a strip at the first point without consuming the blank.");
            var strip = patch.Find("Repair patch");
            float startLength = strip.localScale.x;
            var finalAim = AimAtRepair(end, patchSide);
            DragBlank(finalAim, pressed: false, held: true);
            Check(strip.localScale.x > startLength + .20f && game.HandsBusy, "A held drag stretches the strip towards the second point.");
            DragBlank(finalAim, pressed: false, held: false);
            Check(patch.gameObject.activeSelf && RepairTarget(worker) && !game.HandsBusy &&
                Vector2.Distance(strip.localPosition, (start + end) * .5f) < .10f,
                "A valid release consumes the blank and leaves a strip between the aimed points.");
            Check(stapler.GetComponent<FactoryPhysicsProp>().Take(game), "The stapler can be held after placing the patch.");
            AimAtRepair(start, patchSide);
            advance.Invoke(stapler, new object[] { camera, .40f });
            Staple();
            int Staples() => Enumerable.Range(0, patch.childCount).Count(i => patch.GetChild(i).name == "Repair staple");
            Check(RepairTarget(worker) && Staples() == 1,
                "The first staple remains visible and the worker still needs the second.");
            Staple();
            Check(RepairTarget(worker) && Staples() == 1, "Stapling the same end twice does not release the worker.");

            AimAtRepair(end, patchSide);
            var puppet = worker.puppet;
            var sheet = puppet.GetComponentInChildren<MeshFilter>();
            Vector3 floorCenter = sheet.transform.TransformPoint(sheet.sharedMesh.bounds.center);
            Vector3 fallenPosition = puppet.position;
            Quaternion fallenRotation = puppet.rotation;
            Vector3 workplace = worker.transform.position;
            Staple();
            Check(!RepairTarget(worker) && Staples() == 2, "Stapling the other end closes the repair.");
            Check(Vector3.Distance(puppet.position, fallenPosition) < .05f &&
                Quaternion.Angle(puppet.rotation, fallenRotation) < 3f && accident.GetValue(line) != null,
                "Finishing the repair leaves the fallen worker in place with the line paused.");

            game.objectCarry.Release(false);
            move.Invoke(player, new object[] { home, true });
            var controller = worker.GetComponent<CharacterController>();
            yield return Until(() => controller.enabled, 2.5f, "The patched worker gets up under their own motion.");
            Vector3 gotUp = worker.transform.position;
            Check(puppet.IsChildOf(worker.transform) && Vector3.Dot(puppet.up, Vector3.up) > .95f &&
                Vector3.ProjectOnPlane(gotUp - floorCenter, Vector3.up).magnitude < .36f,
                "The operator stands where their cardboard body was lying.");
            yield return Until(() => accident.GetValue(line) == null, 16f, "The operator walks back before the line restarts.");
            Check(Vector3.ProjectOnPlane(worker.transform.position - workplace, Vector3.up).magnitude < .65f,
                "The repaired operator reaches their workplace while wearing both staples.");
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
