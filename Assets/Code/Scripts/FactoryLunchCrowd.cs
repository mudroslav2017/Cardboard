using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    [DefaultExecutionOrder(-20)]
    public class FactoryLunchCrowd : MonoBehaviour
    {
        enum KitchenCall { None, Checking, Serving }
        public FactoryLunch lunch;
        public CardboardRunner[] workers;
        public Transform[] places, meals, bites;
        public float minimumLunch=27.5f, afterPlayer=7.5f, maximumLunch=35;
        public bool Active {get;private set;}
        public bool Returning {get;private set;}
        public float Elapsed {get;private set;}
        public bool AllInCanteen
        {
            get
            {
                if(!Active || Returning || workers==null)return false;
                foreach(var worker in workers)
                {
                    if(!worker || worker.IsTackDown || !worker.gameObject.activeInHierarchy)continue;
                    var p=worker.transform.position;
                    if(p.x<CardboardFactoryWorld.CanteenWest+.4f || p.x>CardboardFactoryWorld.CanteenEast-.4f ||
                        p.z>CardboardFactoryWorld.CanteenNorth-.6f || p.z<CardboardFactoryWorld.CanteenSouth+.4f)return false;
                }
                return true;
            }
        }
        public int EatingCount {get {int count=0;if(diners!=null) foreach(var diner in diners) if(diner.eating) count++;return count;} }
        sealed class Diner
        {
            public CardboardRunner worker;
            public Vector3 home, goal, foodHome;
            public Quaternion homeRotation, foodRotation;
            public Transform seat;
            public List<Vector3> path;
            public int point;
            public bool eating, done, collecting, atSeat, hasTray, inLine, atQueue;
            public int tray = -1;
            public float eatingTime;
            public int lastPoint;
            public float pointAge, departAfter;
        }
        Diner[] diners;
        FactoryCaptureNavigation navigation;
        FactoryKitchenService kitchenService;
        KitchenCall kitchenCall;
        readonly List<Diner> servingLine = new List<Diner>();
        Collider galleryFloor;
        internal bool UsesGalleryRoutes => Active && galleryFloor;
        internal bool CookedBreakActive => Active && kitchenService;
        internal int WorkersInLine
        {
            get
            {
                int count = 0;
                foreach (var diner in servingLine)
                    if (diner.atQueue) count++;
                return count;
            }
        }
        float playerFinished, servedAt, returnStarted;
        bool emptyReturn;
        readonly List<Collider[]> deliveryCollisions=new List<Collider[]>();
        bool deliveryAccess;
        public void RefreshDeliveryAccess()
        {
            bool allow=lunch && lunch.Carrying && Active && !Returning && CardboardRunner.Player;
            if(allow==deliveryAccess)return;
            RestoreDeliveryCollisions();deliveryAccess=allow;if(!allow)return;
            var shapes=new List<Collider>(CardboardRunner.Player.GetComponentsInChildren<Collider>());
            shapes.AddRange(lunch.tray.GetComponentsInChildren<Collider>());
            for(int i=0;i<workers.Length;i++)
            {
                var place=places[i].position;
                if(Mathf.Abs(place.z-(lunch.destination.position.z+.45f))>2.4f || Mathf.Abs(place.x-lunch.destination.position.x)>4.2f)continue;
                foreach(var other in workers[i].GetComponentsInChildren<Collider>())foreach(var shape in shapes)
                {
                    if(!shape || !other || Physics.GetIgnoreCollision(shape,other))continue;
                    Physics.IgnoreCollision(shape,other,true);deliveryCollisions.Add(new[]{shape,other});
                }
            }
        }
        void RestoreDeliveryCollisions()
        {
            foreach(var pair in deliveryCollisions)if(pair[0] && pair[1])Physics.IgnoreCollision(pair[0],pair[1],false);
            deliveryCollisions.Clear();deliveryAccess=false;
        }
        int Index(CardboardRunner worker)
        {
            if (diners != null)
                for (int i = 0; i < diners.Length; i++)
                    if (diners[i].worker == worker) return i;
            return -1;
        }
        public bool Guides(CardboardRunner worker)
        {int index=Index(worker);return Active && index>=0 && !diners[index].done;}
        public bool IsEating(CardboardRunner worker)
        {int index=Index(worker);return Active && index>=0 && diners[index].eating;}
        internal bool AtTable(CardboardRunner worker)
        {
            int index=Index(worker);
            return Active && index>=0 && (diners[index].eating || diners[index].atSeat || diners[index].atQueue);
        }
        public string Describe(CardboardRunner worker)
        {
            int index=Index(worker);if(diners==null || index<0) return "inactive";
            var diner=diners[index];TryTarget(worker,out var target,out float speed);
            return "home="+diner.home+" goal="+diner.goal+" point="+diner.point+"/"+(diner.path==null?0:diner.path.Count)+
                " next="+target+" speed="+speed+" velocity="+worker.Velocity;
        }
        public void Begin()
        {
            if(Active) return;
            StartLunch(null);
        }
        internal void BeginKitchenService(FactoryKitchenService service) => StartLunch(service);
        internal void ServeKitchenLunch(FactoryKitchenService service)
        {
            if (!Active || Returning || kitchenService != service) StartLunch(service);
            servedAt = Elapsed;
            CollectNextTray();
        }

        void StartLunch(FactoryKitchenService service)
        {
            var previous=Active?diners:null;
            kitchenService=service;
            galleryFloor=service ? service.GalleryFloor : previous!=null ? galleryFloor : null;
            diners=new Diner[workers.Length];
            Active=true;Returning=emptyReturn=false;Elapsed=playerFinished=0;
            servedAt = -1f;
            servingLine.Clear();
            kitchenCall = service && service.QueueEnabled ? KitchenCall.Checking : KitchenCall.None;
            var guests = new List<CardboardRunner>(workers.Length);
            if (service && galleryFloor && !lunch.game.MultiplayerPrototype && lunch.game.craneJob)
                lunch.game.craneJob.SendProductionWorkersToLunch(guests);
            guests.AddRange(workers);
            guests.RemoveAll(worker => worker && worker.IsFolded);
            if (service) guests.RemoveAll(worker => !worker || !worker.gameObject.activeInHierarchy || worker.IsTackDown);
            navigation=LunchNavigation();
            bool inspectCounter = kitchenCall == KitchenCall.Checking && !service.MealReady;
            int nextTray=0;
            for(int i=0;i<workers.Length;i++)
            {
                var worker = i < guests.Count ? guests[i] : null;
                var start = worker ? worker.transform.position : Vector3.zero;
                var prior = worker && previous != null ? System.Array.Find(previous, diner => diner.worker == worker) : null;
                var seat=service ? service.SeatFor(i,places[i]) : places[i];
                if (kitchenCall != KitchenCall.None)
                    while (nextTray < FactoryKitchen.BowlsPerPot && !service.TrayAvailable(nextTray)) nextTray++;
                var diner=new Diner {worker=worker,home=prior==null?start:prior.home,
                    homeRotation=prior!=null?prior.homeRotation:worker?worker.transform.rotation:Quaternion.identity,
                    seat=seat,goal=inspectCounter ? service.QueuePlace(i) : seat.position,
                    foodHome=bites[i].localPosition,foodRotation=bites[i].localRotation,
                    done=!worker || (service && nextTray>=FactoryKitchen.BowlsPerPot),
                    departAfter=i*.65f+(service?Random.Range(0f,.27f):0f)};
                if(service && !diner.done) diner.tray=nextTray++;
                diners[i]=diner;
                if(!diner.done)diner.path=navigation.Path(start,diner.goal);
                meals[i].gameObject.SetActive(false);
            }
        }
        FactoryCaptureNavigation LunchNavigation() =>
            new FactoryCaptureNavigation(.38f,galleryFloor:galleryFloor,crane:lunch.game.craneJob);

        void CollectNextTray()
        {
            if (!CookedBreakActive || Returning || servedAt < 0f) return;
            if (servingLine.Count > 0 && !servingLine[servingLine.Count - 1].atQueue) return;
            foreach (var diner in diners)
                if (!diner.done && diner.collecting) return;
            // The serving counter has one narrow approach shared by all ten trays.
            foreach (var diner in diners)
            {
                if (diner.done || diner.eating || !diner.atSeat) continue;
                diner.atSeat = false;
                diner.collecting = true;
                SetRoute(diner, kitchenService.PickupFor(diner.tray), QueueRoutes(diner));
                break;
            }
        }

        void CheckKitchen(Diner witness)
        {
            if (kitchenCall != KitchenCall.Checking) return;
            servedAt = Elapsed;
            if (kitchenService.MealReady)
            {
                kitchenCall = KitchenCall.Serving;
                foreach (var diner in diners)
                    if (!diner.done && diner.goal != diner.seat.position)
                        SetRoute(diner, diner.seat.position, navigation);
                lunch.game.Toast("Serve one bowl to the worker at the front of the line.", 5f);
                return;
            }
            lunch.game.RegisterMistake("The lunch bell rang before the food was ready.", 1f, witness.worker);
            if (Active) ReturnToWork(empty: true);
        }

        internal bool CanServeTray(int tray) => kitchenCall == KitchenCall.Serving && !Returning &&
            servingLine.Count > 0 && servingLine[0].tray == tray && servingLine[0].atQueue;

        internal void ServeTray(int tray)
        {
            if (!CanServeTray(tray)) return;
            var diner = servingLine[0];
            servingLine.RemoveAt(0);
            servedAt = Elapsed;
            diner.inLine = diner.atQueue = false;
            kitchenService.EnableTrayTarget(tray, false);
            SetRoute(diner, diner.seat.position, QueueRoutes(diner));
            UpdateQueuePositions();
        }

        void UpdateQueuePositions()
        {
            for (int i = 0; i < servingLine.Count; i++)
            {
                var diner = servingLine[i];
                Vector3 goal = kitchenService.QueuePlace(i);
                if (diner.goal == goal) continue;
                kitchenService.EnableTrayTarget(diner.tray, false);
                bool advance = diner.atQueue;
                diner.atQueue = false;
                if (advance)
                {
                    // Everyone already in line advances one place along the same lane.
                    diner.goal = goal;
                    diner.path = new List<Vector3> { goal };
                    diner.point = diner.lastPoint = 0;
                    diner.pointAge = 0f;
                }
                else SetRoute(diner, goal, QueueRoutes(diner));
            }
        }

        void JoinQueue(Diner diner)
        {
            int position = servingLine.Count;
            diner.inLine = true;
            servingLine.Add(diner);
            diner.goal = kitchenService.QueuePlace(position);
            diner.path = new List<Vector3>(3);
            // Come from the tray rack along the open south aisle before turning toward the counter.
            if (position < 9) diner.path.Add(kitchenService.QueuePlace(9));
            if (position < 7) diner.path.Add(kitchenService.QueuePlace(7));
            diner.path.Add(diner.goal);
            diner.point = diner.lastPoint = 0;
            diner.pointAge = 0f;
        }

        FactoryCaptureNavigation QueueRoutes(Diner moving)
        {
            if (servingLine.Count == 0) return navigation;
            var occupied = new List<Vector3>(servingLine.Count);
            foreach (var diner in servingLine)
                if (diner != moving && diner.atQueue) occupied.Add(diner.goal);
            return occupied.Count == 0 ? navigation : navigation.Avoiding(occupied.ToArray());
        }

        static void SetRoute(Diner diner, Vector3 goal, FactoryCaptureNavigation routes)
        {
            diner.goal = goal;
            diner.point = diner.lastPoint = 0;
            diner.pointAge = 0;
            diner.path = routes.Path(diner.worker.transform.position, goal);
        }

        public void BeginFinal()
        {
            if(kitchenService)
            {
                kitchenService.ClearTrays();
                RestoreOperators();
                StartLunch(null);
                return;
            }
            if(!Active){Begin();return;}
            if(!Returning)return;
            Returning=false;Elapsed=playerFinished=0;navigation=LunchNavigation();
            for(int i=0;i<workers.Length;i++)
            {
                var diner=diners[i];diner.eating=diner.done=false;diner.eatingTime=0;diner.point=diner.lastPoint=0;diner.pointAge=0;
                SetRoute(diner,diner.seat.position,navigation);
                meals[i].gameObject.SetActive(false);
            }
        }
        void Update() {Tick(Time.deltaTime);}
        public void Tick(float dt)
        {
            RefreshDeliveryAccess();
            if(!Active || !lunch.game || (lunch.game.MenuActive && !lunch.game.MultiplayerPrototype) ||
                lunch.game.CaptureActive || lunch.game.Ended) return;
            Elapsed+=Mathf.Max(0,dt);
            bool playerDone=kitchenService || lunch.State==LunchState.Served || lunch.State==LunchState.Spilled || lunch.Missed;
            playerFinished=playerDone?playerFinished+Mathf.Max(0,dt):0;
            bool allAte = true;
            foreach (var diner in diners)
            {
                if (diner.done) continue;
                if (diner.eating) diner.eatingTime += Mathf.Max(0, dt);
                if (diner.eatingTime < 6f) allAte = false;
            }
            // An unreachable dining place must not keep every worker in the canteen forever.
            bool finished=allAte && playerFinished>=afterPlayer;
            float travelTime=kitchenService ? galleryFloor ? 65f : 40f : 0f;
            bool deadline=Elapsed-Mathf.Max(0f,servedAt)>=Mathf.Max(minimumLunch,maximumLunch)+travelTime;
            if(!lunch.FinalLunch && !Returning && Elapsed>=minimumLunch && (finished || deadline))
                ReturnToWork();
            bool complete=true,routesDirty=false;
            for(int i=0;i<workers.Length;i++)
            {
                var diner=diners[i];
                var worker=diner.worker;
                if(!worker || !worker.gameObject.activeInHierarchy || worker.IsTackDown || worker.IsFolded)
                {
                    if (!diner.done && diner.inLine)
                    {
                        kitchenService.ReturnEmptyTray(diner.tray);
                        servingLine.Remove(diner);
                        diner.inLine = diner.atQueue = false;
                        UpdateQueuePositions();
                    }
                    diner.done = true;
                    diner.eating = diner.atSeat = false;
                    continue;
                }
                if(diner.done) continue;complete=false;
                if(worker.IsCut) continue;
                // Lunch owns the trip through the doorway; normal work AI resumes inside the workshop.
                if(Returning && !galleryFloor && worker.transform.position.z>CardboardFactoryWorld.WorkshopSouth+1)
                {diner.done=true;worker.PauseFor(0);continue;}
                if (Returning && galleryFloor && Elapsed - returnStarted > (emptyReturn ? 16f : 35f))
                {
                    worker.PlaceAtWorkAnchor(diner.home, true);
                    worker.transform.rotation=diner.homeRotation;
                    diner.done = true;
                    continue;
                }
                if(!diner.eating && !diner.atSeat && !diner.atQueue && (Returning || Elapsed>=diner.departAfter))
                {
                    diner.pointAge=diner.point==diner.lastPoint?diner.pointAge+Mathf.Max(0,dt):0;
                    diner.lastPoint=diner.point;
                    if(diner.pointAge>2) RepathAroundWorkers(i);
                }
                float arrival = Returning ? .75f : diner.collecting ? .65f : .25f;
                if (!NearWaypoint(worker.transform.position,diner.goal,arrival)) continue;
                if (kitchenCall == KitchenCall.Checking)
                {
                    CheckKitchen(diner);
                    if (!Active) return;
                    if (Returning || !NearWaypoint(worker.transform.position, diner.goal, arrival)) continue;
                }
                if(Returning)
                {
                    if (worker.ProductionWorker) worker.PlaceAtWorkAnchor(diner.home, true);
                    diner.done=true;
                    worker.transform.rotation=diner.homeRotation;
                }
                else if(diner.collecting)
                {
                    kitchenService.GiveTray(diner.tray,worker.transform);
                    diner.collecting=false;
                    diner.hasTray = true;
                    if (kitchenCall == KitchenCall.Serving)
                        JoinQueue(diner);
                    else SetRoute(diner,diner.seat.position,navigation);
                    routesDirty=true;
                }
                else if (diner.inLine)
                {
                    if (diner.atQueue) continue;
                    diner.atQueue = true;
                    if (servingLine[0] == diner) kitchenService.EnableTrayTarget(diner.tray, true);
                }
                else if(!diner.eating)
                {
                    if (kitchenService && !diner.hasTray)
                    {
                        if (!diner.atSeat) routesDirty = true;
                        diner.atSeat = true;
                        worker.transform.position = diner.goal;
                        worker.transform.rotation = diner.seat.rotation;
                        continue;
                    }
                    diner.eating=true;worker.transform.position=diner.goal;
                    worker.transform.rotation=diner.seat.rotation;
                    if(kitchenService)kitchenService.ParkTray(diner.tray,kitchenService.MealFor(i,meals[i]));
                    else meals[i].gameObject.SetActive(true);
                    routesDirty=true;
                }
            }
            if(Returning && complete) Active=false;
            CollectNextTray();
            if(routesDirty) AvoidOccupiedPlaces();
        }
        void AvoidOccupiedPlaces()
        {
            var occupied=new List<Vector3>();
            for(int i=0;i<diners.Length;i++)
                if(diners[i].eating || diners[i].atSeat) occupied.Add(diners[i].seat.position);
            var available=navigation.Avoiding(occupied.ToArray());
            for(int i=0;i<diners.Length;i++) if(!diners[i].eating && !diners[i].atSeat && !diners[i].inLine && !diners[i].done)
            {
                var diner=diners[i];
                var routes = servingLine.Count == 0 ? available : QueueRoutes(diner).Avoiding(occupied.ToArray());
                var path=routes.Path(diner.worker.transform.position,diner.goal);
                if(path.Count==0 && kitchenService)
                    path=navigation.Path(diner.worker.transform.position,diner.goal);
                diner.path=path;diner.point=0;diner.pointAge=0;
            }
        }
        void RepathAroundWorkers(int index)
        {
            var occupied=new List<Vector3>();
            var diner=diners[index];
            foreach (var other in workers)
                if (other && other != diner.worker && other.gameObject.activeInHierarchy)
                    occupied.Add(other.transform.position);
            foreach (var other in diners)
                if (other.worker && other.worker.ProductionWorker && other != diner && other.worker.gameObject.activeInHierarchy)
                    occupied.Add(other.worker.transform.position);
            if (CardboardRunner.Player) occupied.Add(CardboardRunner.Player.transform.position);
            var path=navigation.Avoiding(occupied.ToArray()).Path(diner.worker.transform.position,diner.goal);
            if(path.Count==0 && kitchenService)
                path=navigation.Path(diner.worker.transform.position,diner.goal);
            if(path.Count>0) {diner.path=path;diner.point=0;if(Returning) diner.goal=path[path.Count-1];}
            diner.pointAge=0;diner.lastPoint=diner.point;
        }
        public bool TryTarget(CardboardRunner worker,out Vector3 target,out float speed)
        {
            int index=Index(worker);target=worker.transform.position;speed=0;
            if(!Active || index<0 || diners[index].done) return false;
            var diner=diners[index];
            if(diner.eating || diner.atSeat || diner.atQueue || (!Returning && Elapsed<diner.departAfter)) return true;
            speed=galleryFloor ? emptyReturn ? 4.2f : 3f : Returning ? 2.2f : 2.5f;
            if(diner.path==null || diner.path.Count==0) return true;
            float waypointRadius=galleryFloor ? .18f : .10f;
            while(diner.point<diner.path.Count-1 && NearWaypoint(worker.transform.position,diner.path[diner.point],waypointRadius)) diner.point++;
            target=diner.path[diner.point];
            if(diner.point==diner.path.Count-1 && NearWaypoint(worker.transform.position,target,.35f)) target=diner.goal;
            return true;
        }
        bool NearWaypoint(Vector3 position,Vector3 target,float radius)
        {
            Vector3 delta=position-target;
            if(galleryFloor && Mathf.Abs(delta.y)<.48f)delta.y=0f;
            return delta.sqrMagnitude<radius*radius;
        }
        public void PoseDiner(CardboardRunner worker)
        {
            int index=Index(worker);if(index<0) return;
            var diner=diners[index];
            if (diner.atQueue)
            {
                int position = servingLine.IndexOf(diner);
                var direction = position > 0 ? servingLine[position - 1].goal - diner.goal : Vector3.zero;
                worker.transform.rotation = direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : kitchenService.ServingRotation;
                worker.Pose(Elapsed * 2f + index, .07f);
                return;
            }
            if(diner.atSeat)
            {
                worker.Pose(Elapsed * 2f + index, .07f);
                return;
            }
            if(!diner.eating) return;
            float phase=Elapsed*2.4f+index*.83f;
            worker.transform.rotation=diners[index].seat.rotation;
            if(worker.puppet)
            {
                worker.puppet.localPosition=new Vector3(0,-.16f+Mathf.Sin(phase)*.008f,0);
                worker.puppet.localRotation=Quaternion.Euler(3+Mathf.Sin(phase)*3,0,Mathf.Sin(phase*.5f)*1.5f);
            }
            float lift=Mathf.SmoothStep(0,1,Mathf.Max(0,Mathf.Sin(phase)));
            var bite=bites[index];
            Vector3 plate=bite.parent.TransformPoint(diner.foodHome);
            Vector3 mouth=worker.transform.position+Vector3.up*1.57f+worker.transform.forward*.22f;
            if(kitchenService)
            {
                kitchenService.PoseBite(diner.tray,mouth,lift);
                return;
            }
            bite.position=Vector3.Lerp(plate,mouth,lift);
            bite.localRotation=diner.foodRotation*Quaternion.Euler(0,0,lift*25);
        }
        void ReturnToWork(bool empty = false)
        {
            Returning=true;
            emptyReturn=empty;
            returnStarted = Elapsed;
            if(kitchenService)kitchenService.ClearTrays();
            ClearQueue();
            RefreshDeliveryAccess();
            // Remove every meal before sampling navigation: a bite held at a worker's mouth
            // otherwise becomes an obstacle around the route's starting cell.
            for(int i=0;i<workers.Length;i++)
            {
                var diner=diners[i];if(diner.done)continue;diner.eating=diner.collecting=diner.atSeat=false;meals[i].gameObject.SetActive(false);
                bites[i].localPosition=diner.foodHome;bites[i].localRotation=diner.foodRotation;
                diner.worker.Pose(0,0);
            }
            if (!empty) navigation=LunchNavigation();
            for(int i=0;i<workers.Length;i++)
            {
                var diner=diners[i];if(diner.done)continue;
                RouteHome(diner);
            }
        }
        void RouteHome(Diner diner)
        {
            SetRoute(diner, diner.home, navigation);
            if (diner.path.Count > 0) diner.goal = diner.path[diner.path.Count - 1];
        }
        public void Cancel()
        {
            RestoreDeliveryCollisions();
            if(kitchenService)kitchenService.ClearTrays();
            ClearQueue();
            kitchenService=null;
            Active=Returning=false;
            if(meals!=null) foreach(var meal in meals) if(meal) meal.gameObject.SetActive(false);
            if(workers!=null) foreach(var worker in workers) if(worker) worker.Pose(0,0);
            RestoreOperators();
            if(diners!=null) foreach(var diner in diners) diner.eating=diner.atSeat=false;
        }
        void ClearQueue()
        {
            foreach (var diner in servingLine) diner.inLine = diner.atQueue = false;
            servingLine.Clear();
            kitchenCall = KitchenCall.None;
        }
        void RestoreOperators()
        {
            if (diners == null) return;
            foreach(var diner in diners)
            {
                if (diner.worker && diner.worker.ProductionWorker && !diner.done && !diner.worker.IsTackDown)
                {
                    diner.worker.PlaceAtWorkAnchor(diner.home, true);
                    diner.worker.transform.rotation = diner.homeRotation;
                }
            }
        }
        public void ResetLunch()
        {
            Cancel();Elapsed=playerFinished=0;
            if(diners!=null)
            {
                for(int i=0;i<workers.Length;i++)
                {
                    var worker=diners[i].worker;
                    if (!worker) continue;
                    var body=worker.GetComponent<CharacterController>();bool enabled=body && body.enabled;
                    if(body) body.enabled=false;
                    worker.transform.SetPositionAndRotation(diners[i].home,diners[i].homeRotation);
                    if(body) body.enabled=enabled;
                    bites[i].localPosition=diners[i].foodHome;bites[i].localRotation=diners[i].foodRotation;
                }
            }
            diners=null;navigation=null;galleryFloor=null;
        }
        void OnDisable(){RestoreDeliveryCollisions();}
    }
}
