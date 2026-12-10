using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Cardboard.Editor
{
    public static class FactoryRatHuntVerification
    {
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/FactoryShift.unity");
            Verify(UnityEngine.Object.FindAnyObjectByType<CardboardFactoryGame>());
        }

        static void Verify(CardboardFactoryGame game)
        {
            var player = game.GetComponentsInChildren<CardboardRunner>().Single(runner => runner.isPlayer);
            var previous = CardboardRunner.Player;
            CardboardRunner.Player = player;
            game.mainMenu.CloseForFilming();
            try { CheckHunt(game, player); }
            finally { CardboardRunner.Player = previous; }
        }

        static void CheckHunt(CardboardFactoryGame game, CardboardRunner player)
        {
            var hunt = game.ratHunt;
            Check(hunt, "Missing rat hunt in FactoryShift.");
            var hatches = hunt.transform.parent.Find("Maintenance hatches");
            var hatch = hatches.Find("A • workshop hatch").GetComponent<FactoryInteractable>();
            var surface = hatch.transform.Find("Workshop landing");
            var entrance = hatches.Find("A • sewer landing");
            var climb = hatches.Find("A • climb to workshop").GetComponent<FactoryInteractable>();
            var crate = game.kitchen.GetComponentsInChildren<FactoryKitchenControl>().Single(control => control.action == KitchenAction.Rat);
            var delivery = crate.GetComponent<FactoryInteractable>();
            Check(!hunt.GetComponentsInChildren<FactoryInteractable>().Any(target => target.action == FactoryAction.RatDelivery),
                "The kitchen crate is the delivery point.");
            Check(game.kitchen.ratCrateContents && !game.kitchen.ratCrateContents.activeSelf,
                "The crate starts empty.");
            var live = hunt.targets.Where(target => target.food == FactoryRatFood.LiveRat).OrderBy(target =>
                (target.mouth - entrance.position).sqrMagnitude).ToArray();
            var wrong = hunt.targets.Where(target => target.food != FactoryRatFood.LiveRat).ToArray();
            Check(live.Length >= FactoryRatHunt.Quota && wrong.Select(target => target.food).Distinct().Count() == 2,
                "Both forbidden types and enough distinct pipes are present.");
            var focus = typeof(CardboardFactoryGame).GetProperty(nameof(CardboardFactoryGame.Focus));

            void Use(FactoryInteractable target, Vector3 eye)
            {
                Physics.SyncTransforms();
                var goal = target.GetComponentInChildren<Collider>().bounds.center;
                var ray = new Ray(eye, goal - eye);
                var found = game.TargetForRay(ray);
                Check(found == target, "Could not aim at " + target.name + " from " + eye + ", hit " + found?.name);
                Camera.main.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ray.direction));
                focus.SetValue(game, found);
                game.Interact();
            }
            void BeginGrab(FactoryRatTarget target)
            {
                var collider = target.GetComponent<Collider>();
                var action = target.GetComponent<FactoryInteractable>();
                Physics.SyncTransforms();
                foreach (float distance in new[] { 1.55f, 1.1f, 2f })
                for (int angle = 0; angle < 360; angle += 30)
                {
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                    Vector3 eye = target.transform.position + offset + Vector3.up * 1.62f;
                    if (game.TargetForRay(new Ray(eye, collider.bounds.center - eye)) != action) continue;
                    Use(action, eye);
                    return;
                }
                throw new InvalidOperationException("No clear grab ray for " + target.name + " at " +
                    target.transform.position + ", available=" + target.Available + ", can grab=" + hunt.CanGrab);
            }
            void Grab(FactoryRatTarget target)
            {
                BeginGrab(target);
                hunt.AdvancePickup(FactoryRatPickupMotion.EndTime, true);
                hunt.PresentTools();
            }

            hunt.ResetHunt();
            Use(hatch, surface.position + Vector3.up * 1.62f);
            Check(player.InSewer && hunt.CanGrab, "Hatch opens the task.");
            var view = Camera.main.transform;
            Vector3 eyeHome = view.position;
            hunt.PresentTools(.02f);
            Vector3 basketHome = hunt.basket.localPosition, grabberHome = hunt.grabber.localPosition;
            for (int i = 0; i < 12; i++)
            {
                view.position += view.forward * .12f;
                hunt.PresentTools(.02f);
            }
            Check(hunt.basket.localPosition.z < basketHome.z - .1f && hunt.grabber.localPosition.z < grabberHome.z - .1f,
                "Both tools lag behind the player with the carry grip.");
            for (int i = 0; i < 70; i++) hunt.PresentTools(.02f);
            Check(Vector3.Distance(hunt.basket.localPosition, basketHome) < .02f &&
                Vector3.Distance(hunt.grabber.localPosition, grabberHome) < .02f, "Both tools settle when the player stops.");
            view.position = eyeHome;
            var first = live[0];
            Check(!first.Available, "A hidden rat cannot be grabbed.");
            foreach (var rat in live)
            {
                Check(rat.roamRoutes != null && rat.roamRoutes.Length > 0, "Every pipe has a route into the tunnels.");
                for (int i = 0; i < 625 && Vector3.Distance(rat.transform.position, rat.mouth) < 12; i++)
                    rat.Tick(.04f, rat.mouth + Vector3.up * 12);
                Check(rat.Available && Vector3.Distance(rat.transform.position, rat.mouth) >= 12,
                    "A roaming rat travels well beyond its pipe and remains catchable.");
            }
            Vector3 before = first.transform.position;
            first.Tick(.06f, before);
            first.Tick(.06f, before);
            Check(Vector3.Distance(first.transform.position, before) > .13f,
                "A player approaching a roaming rat makes it run.");
            for (int i = 0; i < 350 && first.gameObject.activeSelf; i++) first.Tick(.04f, before);
            Check(!first.Available && !first.gameObject.activeSelf && Vector3.Distance(first.transform.position, first.den) < .02f,
                "A rat flees from the corridor and disappears inside its original pipe.");
            for (int i = 0; i < 145; i++) first.Tick(.04f, first.forage + Vector3.up * 12);
            Check(first.Available, "A rat reappears from the pipe.");

            Grab(wrong.First(target => target.food == FactoryRatFood.RottenRat));
            Check(hunt.Food == 0 && hunt.Strikes == 1 && !game.CaptureActive, "Rotten rat costs one strike and yields zero food.");
            BeginGrab(wrong.First(target => target.food == FactoryRatFood.Droppings));
            hunt.AdvancePickup(FactoryRatPickupMotion.ReleaseTime + .025f, true);
            hunt.PresentTools();
            var swallowed = hunt.PickupVisual;
            Vector3 beforeLunge = view.InverseTransformPoint(swallowed.position);
            hunt.AdvancePickup(.205f, true);
            hunt.PresentTools();
            Vector3 afterLunge = view.InverseTransformPoint(swallowed.position);
            Check(afterLunge.z < beforeLunge.z - .62f && Mathf.Abs(afterLunge.x) < .035f && hunt.Strikes == 1,
                "A forbidden pickup flies straight toward the camera before a strike is added.");
            hunt.AdvancePickup(.35f, true);
            hunt.PresentTools();
            Check(hunt.Food == 0 && hunt.Strikes == 2 && !game.CaptureActive, "Droppings cost one strike and yield zero food.");

            BeginGrab(first);
            Check(hunt.LocalCollecting && first.gameObject.activeSelf && !first.Available &&
                hunt.Food == 0 && !hunt.TryCollect(first), "A grab reserves the visible rat before the jaws arrive.");
            hunt.AdvancePickup(FactoryRatPickupMotion.GripTime + .001f, true);
            hunt.PresentTools();
            Check(!first.gameObject.activeSelf && hunt.PickupVisual && hunt.Food == 0,
                "The rat leaves the floor only when the jaws close.");
            var ratModel = hunt.PickupVisual;
            Vector3 atGrip = ratModel.position;
            hunt.AdvancePickup(.26f, true);
            hunt.PresentTools();
            Vector3 socket = hunt.grabber.TransformPoint(FactoryRatPickupMotion.JawSocket);
            Check(hunt.PickupVisual == ratModel && (ratModel.position - atGrip).sqrMagnitude > .025f &&
                Vector3.Distance(socket, ratModel.position) < .14f, "The same rat lifts with the moving jaws.");
            hunt.CancelPickup();
            Check(first.Available && !hunt.PickupVisual && hunt.Food == 0,
                "An interrupted transfer restores the reserved rat.");

            BeginGrab(first);
            hunt.AdvancePickup(FactoryRatPickupMotion.ReleaseTime + .03f, true);
            hunt.PresentTools();
            var falling = hunt.PickupVisual;
            Vector3 beforeDrop = hunt.basket.InverseTransformPoint(falling.position);
            hunt.AdvancePickup(.16f, true);
            hunt.PresentTools();
            Vector3 afterDrop = hunt.basket.InverseTransformPoint(falling.position);
            Check(hunt.PickupVisual == falling && hunt.Food == 0 && afterDrop.y < beforeDrop.y - .06f &&
                Mathf.Abs(afterDrop.x) < .16f && Mathf.Abs(afterDrop.z) < .12f,
                "The jaws release the rat above the basket and it falls inside before scoring.");
            hunt.AdvancePickup(.12f, true);
            hunt.PresentTools();
            Check(hunt.Food == 1 && !hunt.PickupVisual && hunt.basketContents.Count(rat => rat.activeSelf) == 1,
                "The rat remains visible in its basket slot once it lands.");
            hunt.AdvancePickup(.25f, true);
            Check(!hunt.LocalCollecting && hunt.CanGrab, "The grabber returns to rest and accepts the next rat.");

            foreach (var rat in live.Skip(1).Take(FactoryRatHunt.Quota - 1))
            {
                rat.ResetTarget();
                for (int i = 0; i < 65; i++) rat.Tick(.04f, rat.forage + Vector3.up * 12);
                Grab(rat);
            }
            Check(hunt.Food == FactoryRatHunt.Quota && !hunt.CanGrab && !hunt.CanDeliver &&
                hunt.basketContents.All(rat => rat.activeSelf), "Ten live rats fill the basket and cap the quota.");
            player.UseSewerAccess(entrance, surface);
            Use(climb, entrance.position + Vector3.up * 1.62f);
            Check(!player.InSewer && hunt.CanDeliver, "Climbing out preserves the full basket.");
            Check(crate.Prompt == "E - EMPTY BASKET INTO CRATE", "The crate offers to take the full basket.");
            Use(delivery, delivery.transform.TransformPoint(new Vector3(0, .62f, -1.3f)));
            Check(hunt.Pouring && hunt.LocalHandling && !hunt.Deliver() && !hunt.Delivered && game.kitchen.RatStock == 0,
                "Starting the pour reserves the basket while the crate is still empty.");
            hunt.AdvancePour(.82f, true);
            hunt.PresentTools();
            var firstFall = hunt.PourMotion.Rat(0);
            Check(hunt.PourMotion.Basket && firstFall.gameObject.activeSelf && !game.kitchen.ratCrateContents.activeSelf,
                "The first rat is in flight between the tipped basket and the empty crate.");
            Vector3 fallStart = firstFall.position;
            hunt.AdvancePour(.12f, true);
            hunt.PresentTools();
            Check(firstFall.position.y < fallStart.y - .06f, "A released rat falls while the basket stays tipped.");
            hunt.AdvancePour(.23f, true);
            hunt.PresentTools();
            Check(!firstFall.gameObject.activeSelf && game.kitchen.ratCrateContents.activeSelf &&
                hunt.PourMotion.Rat(FactoryRatHunt.Quota - 1).gameObject.activeSelf && game.kitchen.RatStock == 0,
                "Individual rats remain in the crate as the remaining rats tumble out.");
            hunt.AdvancePour(FactoryRatPour.EndTime, true);
            hunt.PresentTools();
            Check(hunt.Delivered && !hunt.Deliver() && hunt.basketContents.All(rat => !rat.activeSelf),
                "Kitchen accepts the full basket once.");
            Check(game.kitchen.RatStock == FactoryRatHunt.Quota && game.kitchen.ratCrateContents.activeSelf &&
                crate.Prompt.StartsWith("E - TAKE A RAT", StringComparison.Ordinal),
                "The same crate offers rats for cooking after delivery.");
            Check(Enumerable.Range(0, FactoryRatHunt.Quota).All(i => game.kitchen.CrateRat(i).gameObject.activeSelf) &&
                Enumerable.Range(0, FactoryRatHunt.Quota).Select(i => game.kitchen.CrateRat(i).localPosition).Distinct().Count() ==
                FactoryRatHunt.Quota, "All ten rats occupy separate slots inside the crate.");

            hunt.ResetHunt();
            Check(hunt.Food == 0 && hunt.Strikes == 0 && !hunt.Delivered && wrong.All(item => item.Available),
                "A new task restores quota, strikes and forbidden items.");
            Use(hatch, surface.position + Vector3.up * 1.62f);
            for (int i = 0; i < 2 * FactoryRatHunt.StrikeLimit + 1; i++)
            {
                Grab(wrong[i]);
                int pickups = i + 1;
                Check(hunt.Strikes == pickups % FactoryRatHunt.StrikeLimit &&
                    game.Mistakes == pickups / FactoryRatHunt.StrikeLimit,
                    "Every three forbidden pickups add exactly one suspicion mark and reset the strike counter.");
                Check(game.State == FactoryState.Working && !game.CaptureActive && player.InSewer && hunt.CanGrab,
                    "A suspicion mark below the shift limit lets the player keep collecting in the sewer.");
            }
            Debug.Log("Rat hunt verified: animated grip, swallowed hazards, basket pour, ten crate rats, delivery and one suspicion mark per three strikes.");
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
