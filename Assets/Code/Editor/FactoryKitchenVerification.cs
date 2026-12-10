using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    [InitializeOnLoad]
    public static class FactoryKitchenVerification
    {
        const string Pending = "Cardboard.VerifyKitchen";
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;

        static FactoryKitchenVerification() { EditorApplication.update += VerifyWhenReady; }

        public static void InstallAndRunBatch()
        {
            FactoryKitchenInstaller.InstallBatch();
            RunBatch();
        }

        public static void RunBatch()
        {
            try
            {
                FactoryRatHuntVerification.RunBatch();
                SessionState.SetBool(Pending, true);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static void VerifyWhenReady()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            var game = Object.FindAnyObjectByType<CardboardFactoryGame>();
            if (!game || !CardboardRunner.Player || !game.kitchen.Service || !game.kitchen.board.Prop.Body || Time.time < .30f) return;
            SessionState.EraseBool(Pending);
            try
            {
                Verify(game);
                Debug.Log("Kitchen verified: 30-second burner cooking, ladling with real cut pieces, ten servings, tray collection and shift reset.");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static object Call(object target, string method, params object[] arguments) =>
            target.GetType().GetMethod(method, Internal).Invoke(target, arguments);

        static void Verify(CardboardFactoryGame game)
        {
            game.mainMenu.CloseForFilming();
            game.ResetShift();
            var kitchen = game.kitchen;
            var service = kitchen.Service;
            var camera = Camera.main.transform;
            var player = CardboardRunner.Player;
            var cuttingBoard = kitchen.board.transform;
            var ratCrate = kitchen.GetComponentsInChildren<FactoryKitchenControl>().Single(control => control.action == KitchenAction.Rat);
            if (service.GalleryFloor)
                VerifyGalleryLayout(kitchen, camera.GetComponent<Camera>());
            SimulationMode originalSimulation = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                VerifyWorkerCut(game, camera);
                player.transform.position = cuttingBoard.position - cuttingBoard.forward * .95f -
                    Vector3.up * (cuttingBoard.position.y - kitchen.transform.position.y);
                var eyesAtBoard = player.transform.position + Vector3.up * 1.62f;
                camera.position = ratCrate.transform.position + (service.GalleryFloor ? Vector3.right : Vector3.back) * 1.05f +
                    Vector3.up * .74f;
                Aim(camera, ratCrate.transform.position + Vector3.up * .155f);
                InteractWith(game, camera, KitchenAction.Rat);
                Check(!game.objectCarry.Held && !kitchen.ratCrateContents.activeSelf, "An empty rat crate cannot yield an ingredient.");
                game.ratHunt.ApplyCoopProgress(FactoryRatHunt.Quota, 0, false, default);
                InteractWith(game, camera, KitchenAction.Rat);
                Check(game.ratHunt.Pouring && kitchen.RatStock == 0 && !game.objectCarry.Held,
                    "The first E at the crate starts pouring the basket.");
                game.ratHunt.AdvancePour(FactoryRatPour.EndTime, true);
                Check(game.ratHunt.Delivered && kitchen.RatStock == FactoryRatHunt.Quota && !game.objectCarry.Held,
                    "The first E at the crate delivers the full basket.");

                Vector3 crateRatCenter = kitchen.ratCrateContents.GetComponentInChildren<Renderer>().bounds.center;
                Aim(camera, crateRatCenter);
                var boardHome = kitchen.board.home;
                cuttingBoard.SetPositionAndRotation(boardHome.position + Vector3.up, boardHome.rotation);
                kitchen.board.Prop.Body.position = cuttingBoard.position;
                Check(!kitchen.board.ReadyAtStation, "A rat can be picked up while the board is away from its station.");
                InteractWith(game, camera, KitchenAction.Rat);
                var carriedRat = game.objectCarry.Held ? game.objectCarry.Held.GetComponent<FactoryKitchenFood>() : null;
                Check(carriedRat && carriedRat.Rat && !carriedRat.Sliced && kitchen.RatStock == 9 &&
                    Enumerable.Range(0, FactoryRatHunt.Quota).Count(i => kitchen.CrateRat(i).gameObject.activeSelf) == 9,
                    "The second E aimed at the rat takes one whole rat in hand and leaves nine visible in stock.");
                kitchen.board.Dock();
                if (service.GalleryFloor)
                {
                    camera.rotation = Quaternion.Euler(12, 180, 0);
                    MoveGrip(new Vector3(camera.position.x, eyesAtBoard.y, eyesAtBoard.z - .28f));
                    camera.rotation = Quaternion.Euler(7, 0, 0);
                    MoveGrip(eyesAtBoard);
                }
                else camera.position = eyesAtBoard;
                Aim(camera, cuttingBoard.position + Vector3.up * .02f);
                InteractWith(game, camera, KitchenAction.Board, KitchenAction.Prep);
                Step(game, .15f);
                Check(!game.objectCarry.Held && kitchen.board.Contains(carriedRat.Prop.Body.position),
                    "The rat stays on the board when the player puts it down.");
                camera.rotation = Quaternion.Euler(7, 0, 0);
                Step(game, .15f);
                Check(kitchen.Use(KitchenAction.Knife) && !game.PlayerBlocked && !kitchen.Preparing,
                    "Taking the knife leaves free movement and camera look.");
                var knife = game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>();
                Check(knife && !knife.transform.Find("Right grip") && !knife.transform.Find("Left grip") &&
                    !knife.Prop.Body.isKinematic && string.IsNullOrEmpty(game.FocusPrompt),
                    "The knife stays physical and hides both hands and its prompt.");
                Step(game, .20f, true);
                for (int pitch = 10; pitch <= 42; pitch += 2)
                {
                    camera.rotation = Quaternion.Euler(pitch, 0, 0);
                    Step(game, .04f, true);
                }
                Check(LooseFood(kitchen, true).Length == 1, "A slow lowering of the knife does not slice.");
                var rat = LooseFood(kitchen, true).Single();
                Place(rat, cuttingBoard.position + Vector3.up * (.032f - rat.Model.bounds.min.y), cuttingBoard.rotation);
                camera.rotation = Quaternion.Euler(7, 0, 0);
                Step(game, .25f, true);
                Call(knife, "RecordKnifeMotion", 41f);
                camera.rotation = Quaternion.Euler(48, 0, 0);
                Step(game, .20f, true);
                var slices = LooseFood(kitchen, true);
                Check(slices.Length == 2 && slices.All(piece => piece.Sliced && !piece.Prop.Body.isKinematic) &&
                    Mathf.Abs(slices.Sum(piece => piece.Amount) - 1f) < .0001f,
                    "A fast camera flick cuts on physical contact, conserving the original amount.");
                Capture(camera.GetComponent<Camera>(), camera.position, camera.position + camera.forward, "KitchenFlickKnife");
                game.Interact();
                Check(!game.objectCarry.Held, "E returns the knife to the rack.");

                var fried = slices.OrderByDescending(piece => piece.Amount).First();
                var raw = slices.First(piece => piece != fried);
                Check(Vector3.Distance(kitchen.board.home.position, kitchen.pan.home.position) > 2.5f &&
                    Vector3.Distance(kitchen.pan.home.position, kitchen.pot.position) > 1.8f,
                    "The preparation, frying and stockpot stations have clear separation.");
                Vector3 benchView = Vector3.Lerp(kitchen.pan.home.position, kitchen.pot.position, .5f);
                Capture(camera.GetComponent<Camera>(), benchView + new Vector3(0, 1.15f, -5.85f), benchView, "KitchenWorkAreas");
                Check(fried.FryDuration > 20 && fried.FryDuration <= 44 && raw.FryDuration != fried.FryDuration,
                    $"Cut thickness affects the full roasting time ({fried.FryDuration} vs {raw.FryDuration}).");
                Step(game, .26f);
                fried.Prop.Body.linearVelocity = cuttingBoard.right * .35f;
                Step(game, .16f);
                Check((bool)Call(fried, "OnSurface", kitchen.board) && fried.Prop.Body.linearVelocity.magnitude < .22f,
                    "A cut piece on the board settles with light grip.");
                Check(kitchen.Use(KitchenAction.Board), "Take the board with the cuts still on it.");
                Vector3 panApproach = kitchen.pan.transform.position + new Vector3(0, .52f, -1.82f);
                if (service.GalleryFloor)
                {
                    MoveGrip(camera.position + Vector3.right * 2.45f);
                    MoveGrip(new Vector3(camera.position.x, panApproach.y, panApproach.z));
                    MoveGrip(panApproach);
                }
                else camera.position = panApproach;
                Aim(camera, kitchen.pan.transform.position + Vector3.up * .02f);
                InteractWith(game, camera, KitchenAction.Pan, KitchenAction.Burner);
                Step(game, 1.28f);
                Check(slices.All(piece => kitchen.pan.Contains(piece.Prop.Body.position)),
                    "E transfers both cuts from the carried board into the pan.");
                Check(kitchen.Use(KitchenAction.Prep), "Set the empty board back down.");

                void MoveGrip(Vector3 destination)
                {
                    while (camera.position != destination)
                    {
                        camera.position = Vector3.MoveTowards(camera.position, destination, .038f);
                        Step(game, .02f, true);
                    }
                }

                Check(kitchen.Use(KitchenAction.Burner), "The burner lights.");
                Place(raw, cuttingBoard.position + Vector3.up * (.032f - raw.Model.bounds.min.y), cuttingBoard.rotation);
                Place(fried, kitchen.pan.transform.position + Vector3.up * (.029f - fried.Model.bounds.min.y), Quaternion.identity);
                Step(game, fried.FryDuration * .45f);
                Check(fried.FryProgress > .4f && !fried.Fried && !fried.Burnt, "A sitting slice shows progress before it is ready.");
                Step(game, fried.FryDuration * .55f + .18f);
                Check(fried.Fried && fried.ReadyForPot && fried.FryProgress == 1f && kitchen.Prompt(KitchenAction.Pan) == "E - PICK UP FRYING PAN",
                    "One continuous roast is enough, and the pan says the rat is ready.");
                Check(kitchen.Use(KitchenAction.Spatula) && !game.PlayerBlocked &&
                      game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>().Tool == FactoryKitchenUtensil.Kind.Spatula,
                    "The physical spatula can still move cooked food.");
                TurnWithSpatula(game, camera, fried);
                game.Interact();
                Check(kitchen.Use(KitchenAction.Pan), "Take the pan with a cooked slice.");
                camera.position = kitchen.pot.position + new Vector3(0, .58f, -1.20f);
                Aim(camera, kitchen.pot.position + Vector3.up * .11f);
                InteractWith(game, camera, KitchenAction.Pot);
                Step(game, 1.3f);
                Check(Mathf.Abs(kitchen.RatInPot - fried.Amount) < .0001f,
                    "E pours straight into the stockpot from the pan's position.");
                Check(kitchen.Use(KitchenAction.Burner), "Return the empty pan.");
                Place(raw, kitchen.pan.transform.position + Vector3.up * (.029f - raw.Model.bounds.min.y), Quaternion.identity);
                Step(game, raw.FryDuration + 7f);
                Check(raw.Burnt && !raw.ReadyForPot, "Leaving a done piece on the hot pan burns it.");

                game.ResetShift();
                if (service.GalleryFloor)
                {
                    player.GetComponent<CharacterController>().enabled = false;
                    player.transform.position = cuttingBoard.position - cuttingBoard.forward * 1.15f -
                        Vector3.up * (cuttingBoard.position.y - service.GalleryFloor.bounds.max.y);
                    player.GetComponent<CharacterController>().enabled = true;
                }
                kitchen.ReceiveRats(FactoryRatHunt.Quota);
                for (int i = 0; i < 7; i++)
                {
                    Check(kitchen.Use(KitchenAction.Rat), "Take a rat for the full batch.");
                    var wholeRat = game.objectCarry.Held.GetComponent<FactoryKitchenFood>();
                    Check(kitchen.Use(KitchenAction.Board), "Lay the held rat on the board.");
                    SliceForBatch(kitchen, wholeRat);
                    foreach (var piece in LooseFood(kitchen, true))
                    {
                        piece.Fry(piece.FryDuration + .01f);
                        PlaceInPot(kitchen, piece, i);
                    }
                }
                Check(kitchen.Portions == 0 && Mathf.Abs(kitchen.RatInPot - 7) < .001f,
                    "The stockpot accounts for seven sliced and fried rats by original amount.");
                for (int i = 0; i < 7; i++)
                {
                    Check(kitchen.Use(KitchenAction.Potato), "Take a potato.");
                    var potato = game.objectCarry.Held.GetComponent<FactoryKitchenFood>();
                    if (i == 0)
                    {
                        camera.position = cuttingBoard.position + new Vector3(0, .57f, -.87f);
                        Aim(camera, cuttingBoard.position + Vector3.up * .014f);
                        InteractWith(game, camera, KitchenAction.Board);
                        Check(kitchen.Preparing, "Aiming at the board and pressing E starts peeling.");
                    }
                    else Check(kitchen.Use(KitchenAction.Board), "Start peeling on the chopping board.");
                    Check(kitchen.board.Contains(potato.Prop.Body.position), "The potato rests on the chopping board during peeling.");
                    PeelPotato(kitchen, potato, i == 0);
                    Check(potato.Peeled && !game.objectCarry.Held && kitchen.board.Contains(potato.Prop.Body.position),
                        "The peeled potato stays on the same board ready for the knife.");
                    SliceForBatch(kitchen, potato);
                    foreach (var piece in LooseFood(kitchen, false)) PlaceInPot(kitchen, piece, i);
                }
                VerifyStockpot(game, camera);
                Check(kitchen.Portions == 10 && service.BatchCooked && Mathf.Abs(kitchen.PotatoInPot - 7) < .001f &&
                    game.lunch.diners.Active == !service.GalleryFloor,
                    "The stockpot yields ten servings and waits for the bell in the staff gallery.");
                Check(kitchen.Use(KitchenAction.Serve), "Take the ladle when soup is ready.");
                var ladle = game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>();
                var bowls = kitchen.GetComponentsInChildren<FactoryKitchenControl>().Where(control => control.action == KitchenAction.Bowl)
                    .OrderBy(control => control.slot).ToArray();
                for (int i = 0; i < bowls.Length; i++)
                {
                    WalkLadleTo(game, camera, kitchen.pot.position + new Vector3(0, .54f, -1.16f));
                    Aim(camera, kitchen.pot.position + Vector3.up * .07f);
                    Check((bool)Call(kitchen, "UseLadle", camera), "Aimed click dips the ladle into the cooked stockpot.");
                    Step(game, .80f, true);
                    AssertServedPieces(ladle.transform, "One scoop carries broth and real cuts of both ingredients.", false);
                    Check(service.HasScoop && kitchen.Portions == 9 - i, "One scoop uses exactly one serving.");
                    if (i == 1)
                    {
                        PositionAtBowl(game, camera, bowls[0].transform);
                        Check(!(bool)Call(kitchen, "UseLadle", camera) && service.HasScoop,
                            "A filled bowl cannot waste the next scoop.");
                    }
                    PositionAtBowl(game, camera, bowls[i].transform);
                    Check((bool)Call(kitchen, "UseLadle", camera), "Aimed click pours into the selected empty bowl.");
                    if (i == 0)
                    {
                        Step(game, .63f, true);
                        Capture(camera.GetComponent<Camera>(), camera.position, camera.position + camera.forward, "KitchenLadlePour");
                        Step(game, .31f, true);
                    }
                    else Step(game, .88f, true);
                    Check(service.Filled == i + 1 && !service.HasScoop, "Ladle pours exactly one serving.");
                    AssertServedPieces(bowls[i].transform, "Both cut ingredients visibly settle inside the bowl.", true);
                }
                game.Interact();
                Check(kitchen.Portions == 0 && game.lunch.diners.EatingCount == 0, "Workers wait to eat until the trays are served.");
                if (service.GalleryFloor)
                {
                    Check(!game.lunch.diners.Active, "Ten filled bowls do not summon the workers by themselves.");
                    var bell = kitchen.GetComponentsInChildren<FactoryKitchenControl>().Single(control => control.action == KitchenAction.Bell);
                    Vector3 handle = bell.transform.TransformPoint(new Vector3(0, .42f, -.34f));
                    camera.position = handle + service.ServingForward * 1.25f + Vector3.up * .32f;
                    Aim(camera, handle);
                    InteractWith(game, camera, KitchenAction.Bell);
                    VerifyServingLine(game, camera, bowls);
                }
                else for (int i = 0; i < bowls.Length; i++)
                {
                    Check(bowls[i].Use() && kitchen.Use(KitchenAction.Tray, bowls.Length - 1 - i), "Pick up and plate a bowl on any empty tray.");
                    AssertServedPieces(bowls[i].transform, "Both ingredients stay in the bowl on the tray.", true);
                }
                VerifyWorkers(game);
                game.ResetShift();
                Check(kitchen.RatStock == 0 && !kitchen.ratCrateContents.activeSelf &&
                    kitchen.Portions == 0 && service.Filled == 0 && service.Plated == 0 &&
                    !service.BatchCooked && !game.lunch.diners.Active && !game.objectCarry.Held &&
                    kitchen.board.ReadyAtStation && kitchen.pan.ReadyAtStation, "Shift reset clears the entire batch and restores the tools.");
            }
            finally { Physics.simulationMode = originalSimulation; }
        }

        static void VerifyServingLine(CardboardFactoryGame game, Transform camera, FactoryKitchenControl[] bowls)
        {
            var kitchen = game.kitchen;
            var service = kitchen.Service;
            var crowd = game.lunch.diners;
            var workers = Object.FindObjectsByType<CardboardRunner>().Where(worker => !worker.isPlayer).ToArray();
            var doors = Object.FindObjectsByType<FactoryDoor>(FindObjectsInactive.Exclude);
            var trays = kitchen.GetComponentsInChildren<FactoryKitchenControl>().Where(control => control.action == KitchenAction.Tray).ToArray();
            var waiting = typeof(FactoryLunchCrowd).GetProperty("WorkersInLine", Internal);
            bool Ready(FactoryKitchenControl tray) => (bool)Call(crowd, "CanServeTray", tray.slot);
            void RunUntil(Func<bool> ready, int frames)
            {
                for (int i = 0; i < frames && !ready(); i++)
                {
                    crowd.Tick(.04f);
                    foreach (var worker in workers) worker.TickMovement(.04f);
                    foreach (var door in doors) door.Tick(.04f);
                    Physics.SyncTransforms();
                }
            }

            RunUntil(() => (int)waiting.GetValue(crowd) == bowls.Length, 2400);
            Check((int)waiting.GetValue(crowd) == bowls.Length && game.Mistakes == 0 && service.Plated == 0,
                "Ten workers take empty trays and wait in a line without serving themselves. " +
                string.Join(" | ", workers.Where(crowd.Guides).Select(worker => worker.name + " " + worker.transform.position + " " + crowd.Describe(worker))));
            var order = trays.OrderBy(tray => (tray.transform.parent.position - (Vector3)Call(service, "QueuePlace", 0)).sqrMagnitude).ToArray();
            for (int i = 0; i < bowls.Length; i++)
            {
                var previous = service.Plated;
                RunUntil(() => Ready(order[i]), 450);
                Check(trays.Count(Ready) == 1 && Ready(order[i]), "The next worker moves to the front of the serving line.");
                Check(bowls[i].Use(), "Pick up one filled bowl.");
                if (i == 0) Check(!order[1].Use() && service.Plated == 0 && game.objectCarry.Held,
                    "The player cannot skip the person at the front of the line.");
                var tray = order[i];
                Vector3 target = tray.transform.TransformPoint(Vector3.up * .018f);
                camera.position = target + service.ServingForward * 1.3f + Vector3.up * .42f;
                Aim(camera, target);
                InteractWith(game, camera, KitchenAction.Tray);
                Check(service.Plated == previous + 1 && bowls[i].transform.parent == tray.transform,
                    "The worker at the front receives exactly one bowl on the tray in their hands.");
                AssertServedPieces(bowls[i].transform, "Both ingredients stay in the bowl on the moving tray.", true);
            }
        }

        static void VerifyGalleryLayout(FactoryKitchen kitchen, Camera camera)
        {
            var floor = kitchen.Service.GalleryFloor.bounds;
            var room = kitchen.transform.parent;
            var deck = room.parent.Find("Staff gallery deck").GetComponent<Collider>().bounds;
            var tables = room.Find("Dining tables");
            Check(Mathf.Abs(floor.max.y - deck.max.y) < .01f && Mathf.Abs(floor.max.z - deck.min.z) < .002f &&
                tables.childCount == 4 && tables.Cast<Transform>().Sum(table =>
                    table.Cast<Transform>().Count(child => child.name == "Round cardboard stool")) == 24,
                "The kitchen deck joins the staff gallery at the same height and has four six-seat dining tables.");
            Vector3 center = new Vector3(floor.center.x, floor.max.y, floor.center.z);
            Capture(camera, center + Vector3.up * 12f, center, "StaffGalleryKitchenPlan", 7.6f, 8.9f);
        }

        static void VerifyStockpot(CardboardFactoryGame game, Transform camera)
        {
            var kitchen = game.kitchen;
            var stove = kitchen.GetComponentsInChildren<FactoryKitchenControl>().Single(control => control.action == KitchenAction.SoupBurner);
            var rim = kitchen.pot.GetComponentsInChildren<MeshFilter>().First(mesh => mesh.name == "Cut rat in soup");
            Vector3 rest = kitchen.pot.position;
            Vector3 storedPiece = rim.transform.localPosition;
            kitchen.TickCooking(31f);
            Check(kitchen.Portions == 0 && kitchen.Prompt(KitchenAction.Pot).Contains("30 S"),
                "A full stockpot stays cold on the trivet.");

            void PickUpPot()
            {
                camera.position = kitchen.pot.position + new Vector3(0, .52f, -1.35f);
                Aim(camera, kitchen.pot.position + Vector3.up * .06f);
                InteractWith(game, camera, KitchenAction.Pot);
                Check(game.objectCarry.Held && game.objectCarry.Held.transform == kitchen.pot, "E picks up the stockpot.");
                Check((bool)Call(kitchen, "IgnoreHeldCollider", kitchen.pot.GetComponent<Collider>()),
                    "The stockpot in hand does not block aiming at the burner.");
            }

            void UseBurner()
            {
                camera.position = stove.transform.position + new Vector3(0, .46f, -.95f);
                Aim(camera, stove.transform.position + new Vector3(0, 0, -.39f));
                InteractWith(game, camera, KitchenAction.SoupBurner);
            }

            PickUpPot();
            UseBurner();
            Check(!game.objectCarry.Held && (rest - kitchen.pot.position).magnitude > .7f && rim.transform.localPosition == storedPiece,
                "The full stockpot and its cut ingredients dock together on the burner.");
            kitchen.TickCooking(40f);
            Check(kitchen.Portions == 0 && kitchen.Prompt(KitchenAction.Pot).Contains("LIGHT SOUP BURNER"),
                "The cold burner does not cook the soup.");

            UseBurner();
            kitchen.TickCooking(12f);
            Check(kitchen.Portions == 0 && kitchen.Prompt(KitchenAction.Pot).Contains("18 S"),
                "The lit burner cooks for twelve of the thirty seconds.");
            Capture(camera.GetComponent<Camera>(), kitchen.pot.position + new Vector3(.46f, .69f, -1.61f),
                kitchen.pot.position, "KitchenStockpotOnBurner");
            PickUpPot();
            kitchen.TickCooking(35f);
            Check(kitchen.Portions == 0 && kitchen.Prompt(KitchenAction.SoupBurner) == "E - SET STOCKPOT ON BURNER",
                "Lifting the pot pauses the cooking timer.");
            UseBurner();
            kitchen.TickCooking(17.95f);
            Check(kitchen.Portions == 0, "Cooking has not finished before thirty seconds of heat.");
            kitchen.TickCooking(.06f);
            Check(kitchen.Portions == 10, "Cooking finishes after thirty seconds of accumulated heat.");
        }

        static void PositionAtBowl(CardboardFactoryGame game, Transform camera, Transform bowl)
        {
            WalkLadleTo(game, camera, bowl.position + Vector3.up * .54f - game.kitchen.Service.ServingForward * 1.08f);
            Aim(camera, bowl.position + Vector3.up * .026f);
        }

        static void WalkLadleTo(CardboardFactoryGame game, Transform camera, Vector3 destination)
        {
            camera.rotation = Quaternion.Euler(18f, 0, 0);
            while (camera.position != destination)
            {
                camera.position = Vector3.MoveTowards(camera.position, destination, .055f);
                Step(game, .02f, true);
            }
            Check(game.objectCarry.Held && game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>().Tool == FactoryKitchenUtensil.Kind.Ladle,
                "The ladle stays held while walking between the stockpot and bowls.");
        }

        static void AssertServedPieces(Transform vessel, string message, bool inBowl)
        {
            var chunks = vessel.GetComponentsInChildren<MeshFilter>().Where(mesh =>
                mesh.name == "Cut rat in soup" || mesh.name == "Cut potato in soup").ToArray();
            Check(chunks.Any(mesh => mesh.name == "Cut rat in soup") && chunks.Any(mesh => mesh.name == "Cut potato in soup") &&
                chunks.All(mesh => mesh.sharedMesh && !mesh.GetComponent<Rigidbody>() && (!inBowl ||
                    LocalBowlFit(mesh, vessel))), message);
        }

        static bool LocalBowlFit(MeshFilter chunk, Transform bowl)
        {
            var center = bowl.InverseTransformPoint(chunk.transform.TransformPoint(chunk.sharedMesh.bounds.center));
            var extents = chunk.sharedMesh.bounds.extents * chunk.transform.localScale.x;
            return new Vector2(center.x, center.z).magnitude + new Vector2(extents.x, extents.z).magnitude < .104f &&
                center.y > .04f && center.y < .068f;
        }

        static void VerifyWorkers(CardboardFactoryGame game)
        {
            var crowd = game.lunch.diners;
            var guests = Object.FindObjectsByType<CardboardRunner>().Where(crowd.Guides).ToArray();
            var workshopGuests = guests.Where(worker => crowd.workers.Contains(worker)).ToArray();
            var simulatedWorkers = guests.Union(crowd.workers).ToArray();
            var doors = Object.FindObjectsByType<FactoryDoor>(FindObjectsInactive.Exclude);
            const float step = .04f;
            int mostEating = 0;
            int frames = game.kitchen.Service.GalleryFloor ? 2500 : 1750;
            for (int i = 0; i < frames && mostEating < FactoryKitchen.BowlsPerPot; i++)
            {
                crowd.Tick(step);
                foreach (var worker in simulatedWorkers) worker.TickMovement(step);
                foreach (var door in doors) door.Tick(step);
                Physics.SyncTransforms();
                mostEating = Mathf.Max(mostEating, crowd.EatingCount);
            }
            if (mostEating != FactoryKitchen.BowlsPerPot)
                foreach (var worker in guests)
                {
                    crowd.TryTarget(worker,out var next,out _);
                    Vector3 direction=Vector3.ProjectOnPlane(next-worker.transform.position,Vector3.up);
                    var capsule=worker.GetComponent<CharacterController>();
                    Vector3 center=worker.transform.TransformPoint(capsule.center);
                    Vector3 vertical=Vector3.up*(capsule.height*.5f-capsule.radius);
                    var hits=Physics.CapsuleCastAll(center-vertical,center+vertical,capsule.radius-.01f,
                        direction.normalized,Mathf.Min(.8f,direction.magnitude),~0,QueryTriggerInteraction.Ignore);
                    Debug.Log($"{worker.name}: {worker.transform.position} {crowd.Describe(worker)} " +
                        $"contacts={string.Join(", ",hits.Where(hit=>hit.collider!=capsule).Select(hit=>hit.collider.name+" "+hit.distance))}");
                }
            Check(mostEating == FactoryKitchen.BowlsPerPot,
                $"All ten dedicated diners collect a tray and take it to a table (found {mostEating}).");
            if (!game.kitchen.Service.GalleryFloor) return;
            for (int i = 0; i < frames && crowd.Active; i++)
            {
                crowd.Tick(step);
                foreach (var worker in simulatedWorkers) worker.TickMovement(step);
                foreach (var door in doors) door.Tick(step);
                Physics.SyncTransforms();
            }
            Check(!crowd.Active && workshopGuests.All(worker => !game.craneJob.InHall(worker.transform.position)),
                "The workshop diners leave the gallery after lunch.");
        }

        static void InteractWith(CardboardFactoryGame game, Transform camera, params KitchenAction[] actions)
        {
            Physics.SyncTransforms();
            var found = game.TargetForRay(new Ray(camera.position, camera.forward));
            Check(found && found.TryGetComponent(out FactoryKitchenControl control) && actions.Contains(control.action),
                "The intended vessel is reachable with loaded cookware in hand.");
            typeof(CardboardFactoryGame).GetProperty(nameof(CardboardFactoryGame.Focus)).SetValue(game, found);
            game.Interact();
        }

        static void PeelPotato(FactoryKitchen kitchen, FactoryKitchenFood potato, bool verifyCoverage)
        {
            var pointer = new Vector2(0, .13f);
            var peel = typeof(FactoryKitchenFood).GetField("potatoSkin", Internal).GetValue(potato);
            void Move(Vector2 target, bool cutting)
            {
                kitchen.MovePrepTool((target - pointer) / .0026f, cutting);
                pointer = target;
            }

            if (verifyCoverage)
            {
                Move(new Vector2(-.225f, .11f), false);
                Move(new Vector2(-.225f, -.11f), true);
                Check(potato.PeelProgress == 0, "A scrape beside the potato does not peel any skin.");
                Move(new Vector2(0, .11f), false);
                Move(new Vector2(0, -.11f), true);
                float partial = potato.PeelProgress;
                var display = potato.GetComponent<MeshFilter>().sharedMesh;
                var surface = new MaterialPropertyBlock();
                potato.GetComponent<Renderer>().GetPropertyBlock(surface, 0);
                var coverage = surface.GetTexture("_BaseMap") as Texture2D;
                Check(partial > .13f && partial < .35f && display.subMeshCount == 1 &&
                      coverage && coverage.GetPixels32().Distinct().Count() > 12,
                    "One wider stroke reveals a local patch with a smooth texture border.");
                Capture(Camera.main, kitchen.PrepCameraPosition, potato.transform.position, "KitchenPotatoPeeling");
                Move(new Vector2(0, .11f), false);
                Move(new Vector2(0, -.11f), true);
                Check(Mathf.Approximately(potato.PeelProgress, partial), "Re-scraping the same patch does not advance peeling.");
                kitchen.EndPrep();
                Physics.SyncTransforms();
                Vector3 eye = potato.transform.position + new Vector3(0, .66f, -.67f);
                var target = kitchen.game.TargetForRay(new Ray(eye, potato.transform.position - eye));
                Check(target && target.transform == potato.transform, "The partial potato can be selected on the board.");
                typeof(CardboardFactoryGame).GetProperty(nameof(CardboardFactoryGame.Focus)).SetValue(kitchen.game, target);
                kitchen.game.Interact();
                Check(kitchen.Preparing && Mathf.Approximately(potato.PeelProgress, partial),
                    "E resumes the same potato and its existing patches directly on the board.");
                pointer = new Vector2(0, .13f);
            }

            for (int rotation = 0; rotation < 12 && !potato.Peeled; rotation++)
            {
                for (int row = -1; row <= 1 && !potato.Peeled; row++)
                {
                    Move(new Vector2(-.17f, row * .05f), false);
                    Move(new Vector2(.17f, row * .05f), true);
                }
                if (!potato.Peeled) Call(kitchen, "TurnPotato", 30f);
            }
            Check(potato.Peeled && potato.PeelProgress == 1 && !kitchen.Preparing,
                $"Turning and scraping the rest of the surface completes peeling ({potato.PeelProgress:P1}).");
            float measured = (float)peel.GetType().GetProperty("Progress").GetValue(peel);
            Check(measured >= .95f && measured < 1f,
                $"The last patches finish automatically above 95% actual coverage (measured {measured:P2}).");
        }

        static void SetUtensil(FactoryKitchenUtensil tool, float tilt, bool dipping)
        {
            typeof(FactoryKitchenUtensil).GetProperty(nameof(FactoryKitchenUtensil.Dipping)).SetValue(tool, dipping);
            typeof(FactoryKitchenUtensil).GetProperty(nameof(FactoryKitchenUtensil.Tilt)).SetValue(tool, tilt);
        }

        static void TurnWithSpatula(CardboardFactoryGame game, Transform camera, FactoryKitchenFood food)
        {
            var tool = game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>();
            var pan = game.kitchen.pan.transform;
            Vector3 level = pan.position + Vector3.up * .032f;
            Vector3 piece = food.Prop.Body.position;
            Vector3 firstFace = Quaternion.Inverse(food.Prop.Body.rotation) * Vector3.up;
            camera.position = new Vector3(piece.x, game.kitchen.transform.position.y + 1.62f, pan.position.z - 1.02f);
            Aim(camera, new Vector3(piece.x, level.y, piece.z - .145f));
            Step(game, .30f, true);
            SetUtensil(tool, 0, true);
            Step(game, .26f, true);
            Aim(camera, new Vector3(piece.x, level.y, piece.z + .006f));
            Step(game, .30f, true);
            var candidate = typeof(FactoryKitchenUtensil).GetField("spatulaContact", Internal).GetValue(tool);
            Vector3 afterSlide = food.Prop.Body.position - tool.Tip;
            SetUtensil(tool, 0, false);
            Step(game, .36f, true);
            Check(food.Prop.Body.position.y > piece.y + .065f,
                $"Sliding and raising the real spatula lifts the slice ({food.Prop.Body.position.y - piece.y:F3} m, " +
                $"contact {candidate}, difference {afterSlide:F3}, tool {tool.Tip - pan.position:F3}, desired {game.objectCarry.TargetPosition - pan.position:F3}, " +
                $"food {food.Prop.Body.position - pan.position:F3}, joint {food.GetComponent<ConfigurableJoint>()}).");
            SetUtensil(tool, 124f, false);
            Step(game, .8f, true);
            float facing = Vector3.Dot(food.Prop.Body.rotation * firstFace, Vector3.up);
            Check(facing < .62f && game.kitchen.pan.Contains(food.Prop.Body.position),
                $"Rolling the actual spatula lands the slice on a fresh face ({facing:F2}, {food.Prop.Body.position - pan.position:F3}).");
        }

        static void VerifyWorkerCut(CardboardFactoryGame game, Transform camera)
        {
            var worker = game.crowd.runners.First(runner => runner && !runner.isPlayer);
            var controller = worker.GetComponent<CharacterController>();
            var home = new Pose(worker.transform.position, worker.transform.rotation);
            var view = new Pose(camera.position, camera.rotation);
            bool walking = controller.enabled;
            try
            {
                worker.transform.SetPositionAndRotation(new Vector3(0, 15, 0), Quaternion.identity);
                Physics.SyncTransforms();
                camera.SetPositionAndRotation(worker.transform.position + new Vector3(0, 1.62f, -1.19f), Quaternion.Euler(-25, 0, 0));
                Check(game.kitchen.Use(KitchenAction.Knife), "The kitchen knife can be carried to a worker.");
                var knife = game.objectCarry.Held.GetComponent<FactoryKitchenUtensil>();
                Step(game, .72f, true);
                for (int pitch = -22; pitch <= 17; pitch += 3)
                {
                    camera.rotation = Quaternion.Euler(pitch, 0, 0);
                    Step(game, .04f, true);
                }
                Check(controller.enabled && worker.puppet.gameObject.activeSelf, "Slow blade contact leaves the worker intact.");

                camera.rotation = Quaternion.Euler(-25, 0, 0);
                Step(game, .35f, true);
                Call(knife, "RecordKnifeMotion", 41f);
                camera.rotation = Quaternion.Euler(25, 0, 0);
                Step(game, .20f, true);
                var parts = Object.FindObjectsByType<Rigidbody>().Where(body => body.name == "Cut cardboard piece").ToArray();
                Check(!controller.enabled && !worker.puppet.gameObject.activeSelf && parts.Length == 2 &&
                    parts.All(part => !part.isKinematic && part.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(1) > 0),
                    "A fast blade contact splits the worker into two physical cardboard pieces.");

                var cut = worker.GetComponent("FactoryWorkerCut");
                var snapshot = Call(cut, "Snapshot", 0);
                cut.GetType().GetField("recoverAt", Internal).SetValue(cut, Time.time - 1f);
                Call(cut, "Update");
                Check(controller.enabled && worker.puppet.gameObject.activeSelf && parts.All(part => !part.gameObject.activeSelf),
                    "Recovery removes both pieces and returns control to the worker.");

                var decoded = JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType());
                var apply = cut.GetType().GetMethod("ApplySnapshot", BindingFlags.Static | BindingFlags.NonPublic);
                apply.Invoke(null, new[] { worker, decoded, game.kitchen });
                apply.Invoke(null, new[] { worker, decoded, game.kitchen });
                var replicas = Object.FindObjectsByType<MeshFilter>().Where(part => part.name == "Cut cardboard piece").ToArray();
                Check(!worker.puppet.gameObject.activeSelf && replicas.Length == 2 &&
                    replicas.All(part => !part.GetComponent<Rigidbody>() &&
                        parts.Any(body => Vector3.Distance(body.transform.position, part.transform.position) < .001f)),
                    "A serialized co-op snapshot displays both cut pieces at the host positions without duplicating them.");
            }
            finally
            {
                var cut = worker.GetComponent("FactoryWorkerCut");
                if (cut) Call(cut, "Restore");
                game.objectCarry.Release(false);
                worker.transform.SetPositionAndRotation(home.position, home.rotation);
                controller.enabled = walking;
                camera.SetPositionAndRotation(view.position, view.rotation);
            }
        }

        static void Aim(Transform camera, Vector3 at) => camera.rotation = Quaternion.LookRotation(at - camera.position);

        static void SliceForBatch(FactoryKitchen kitchen, FactoryKitchenFood food)
        {
            Vector3 cut = food.Prop.Body.position + food.Prop.Body.rotation * food.Model.bounds.center;
            Check((bool)Call(kitchen, "TryCut", food, cut, Vector3.forward), "A physical ingredient can be split through its center.");
        }

        static void PlaceInPot(FactoryKitchen kitchen, FactoryKitchenFood piece, int i)
        {
            Vector3 offset = Quaternion.Euler(0, i * 51f, 0) * Vector3.forward * .15f;
            Place(piece, kitchen.pot.position + Vector3.up * .17f + offset, Quaternion.identity);
            kitchen.TickCooking(.02f);
        }

        static FactoryKitchenFood[] LooseFood(FactoryKitchen kitchen, bool rat) =>
            kitchen.GetComponentsInChildren<FactoryKitchenFood>().Where(piece => piece.Rat == rat && piece.transform.parent == kitchen.transform).ToArray();

        static void Place(FactoryKitchenFood piece, Vector3 position, Quaternion rotation)
        {
            var body = piece.Prop.Body;
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            piece.transform.SetPositionAndRotation(position, rotation);
        }

        static void Step(CardboardFactoryGame game, float seconds, bool grip = false)
        {
            Physics.SyncTransforms();
            for (int i = 0; i < Mathf.CeilToInt(seconds / .02f); i++)
            {
                if (grip) game.objectCarry.TickGrip();
                Physics.Simulate(.02f);
                game.kitchen.TickCooking(.02f);
                if (game.objectCarry.Held && game.objectCarry.Held.TryGetComponent(out FactoryKitchenUtensil tool) &&
                    tool.Tool == FactoryKitchenUtensil.Kind.Ladle)
                    Call(game.kitchen.Service, "Tick", tool, .02f);
            }
        }

        static void Check(bool result, string message)
        {
            if (!result) throw new InvalidOperationException(message);
            Debug.Log("PASS " + message);
        }

        static void Capture(Camera camera, Vector3 position, Vector3 lookAt, string name, float orthoSize = 0, float near = 0)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var pose = new Pose(camera.transform.position, camera.transform.rotation);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            bool previousOrthographic = camera.orthographic;
            float previousSize = camera.orthographicSize, previousNear = camera.nearClipPlane;
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position,
                    orthoSize > 0 ? Vector3.forward : Vector3.up));
                if (orthoSize > 0)
                {
                    camera.orthographic = true;
                    camera.orthographicSize = orthoSize;
                    camera.nearClipPlane = near;
                }
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                pixels.Apply();
                File.WriteAllBytes("Logs/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                camera.orthographic = previousOrthographic;
                camera.orthographicSize = previousSize;
                camera.nearClipPlane = previousNear;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
