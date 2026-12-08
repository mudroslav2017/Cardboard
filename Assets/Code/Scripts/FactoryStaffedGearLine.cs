using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    public sealed class FactoryStaffedGearLine : MonoBehaviour
    {
        const int OutputLimit = 6;
        const float Aisle = 2.15f;
        const float WalkSpeed = 2.25f;
        const float NoticeDistance = 3.2f;

        [SerializeField] CardboardFactoryGame game;
        [SerializeField] FactoryProductionModels models;
        [SerializeField] Material cardboard, edge, ink;
        [SerializeField] Transform intakeDrop;
        [SerializeField] Operator press, lathe, drill;
        [SerializeField, Range(0f, 1f)] float defectChance = .15f;

        [Serializable]
        sealed class Operator
        {
            public Transform root, puppet, hands;
            CharacterController controller;
            CardboardRunner worker;
            FactoryWorkerImpact reaction;
            FactorySoakedCardboard wet;

            internal CardboardRunner Worker => worker;
            internal MeshFilter Sheet { get; private set; }
            internal bool Interrupted => worker && (worker.IsTackDown || worker.HeldForDrawing) ||
                reaction && reaction.Reacting || wet && wet.IsWet;
            internal Vector3 offset, scale = Vector3.one;
            internal Quaternion workPose = Quaternion.identity;
            internal float nextNotice, lookUntil;
            internal float phase, pace = 1f;

            internal void Bind()
            {
                controller = root.GetComponent<CharacterController>();
                worker = root.GetComponent<CardboardRunner>();
                reaction = root.GetComponent<FactoryWorkerImpact>();
                wet = root.GetComponent<FactorySoakedCardboard>();
                phase = (worker ? worker.personality : 0) * 1.43f;
                var sheet = Sheet = puppet.GetComponentInChildren<MeshFilter>(true);
                if (sheet && sheet.TryGetComponent<MeshRenderer>(out _) && !sheet.GetComponent<CardboardDrawingSurface>())
                    sheet.gameObject.AddComponent<CardboardDrawingSurface>();
                if (sheet && sheet.TryGetComponent<MeshCollider>(out var drawingCollider))
                {
                    drawingCollider.sharedMesh = sheet.sharedMesh;
                    // The marker needs the detailed mesh. Walking still uses each worker's capsule.
                    drawingCollider.excludeLayers |= 1 << root.gameObject.layer;
                }
            }

            internal void Move(Vector3 feet, float maxStep, bool reset = false)
            {
                var world = root.parent.TransformPoint(feet);
                if (reset && worker) worker.PlaceAtWorkAnchor(world, true);
                else if (controller && controller.enabled)
                    controller.Move(Vector3.ClampMagnitude(world - root.position, maxStep));
                else root.position = world;
            }

            internal void Pose(Vector3 position, Quaternion rotation)
            {
                offset = position;
                workPose = rotation;
                scale = Vector3.one;
            }

            internal void PoseAccident(Vector3 position, Quaternion rotation, Vector3 shape)
            {
                offset = root.InverseTransformPoint(position);
                workPose = Quaternion.Inverse(root.rotation) * rotation;
                scale = shape;
            }
        }

        sealed class Handoff
        {
            public Operator receiver;
            public FactoryProductionPiece piece;
        }

        readonly Handoff flatStock = new Handoff();
        readonly Handoff cutStock = new Handoff();
        readonly HashSet<FactoryProductionPiece> workpieces = new HashSet<FactoryProductionPiece>();
        readonly HashSet<FactoryProductionPiece> movingPieces = new HashSet<FactoryProductionPiece>();
        readonly Dictionary<FactoryProductionPiece, (Transform anchor, Pose grip)> droppedPieces =
            new Dictionary<FactoryProductionPiece, (Transform, Pose)>();
        readonly List<FactoryPhysicsProp> output = new List<FactoryPhysicsProp>(OutputLimit);
        Vector3 cutterHome, quillHome;
        Quaternion spindleHome, quillRotation;
        bool running;
        Operator accidentOperator;
        FactoryProductionPiece accidentPiece;
        Transform drillGesture;

        bool ShiftActive => !game.MultiplayerPrototype && !game.MenuActive && !game.FilmActive &&
            !game.CaptureActive && !game.Ended && !game.IntroBusy && !game.EndingBusy;
        bool Working => ShiftActive && !OperatorsAtLunch;

        bool OperatorsAtLunch
        {
            get
            {
                var diners = game.lunch ? game.lunch.diners : null;
                return diners && diners.CookedBreakActive &&
                    (diners.Guides(press.Worker) || diners.Guides(lathe.Worker) || diners.Guides(drill.Worker));
            }
        }

        bool CanWork(Operator actor)
        {
            if (accidentOperator != null) return actor == accidentOperator && ShiftActive && !actor.Worker.Injured;
            return Working && droppedPieces.Count == 0 && !actor.Interrupted;
        }

        internal void SendOperatorsToLunch(List<CardboardRunner> workers)
        {
            foreach (var actor in new[] { press, lathe, drill })
            {
                if (actor == accidentOperator) continue;
                workers.Add(actor.Worker);
                actor.puppet.localScale = Vector3.one;
            }
            foreach (var piece in workpieces)
            {
                if (!piece || piece.IsLoose || piece == accidentPiece) continue;
                var part = piece.transform;
                var anchor = part.parent;
                if (droppedPieces.ContainsKey(piece) || movingPieces.Contains(piece) ||
                    anchor == press.hands || anchor == lathe.hands || anchor == drill.hands)
                {
                    droppedPieces.TryAdd(piece, (anchor, new Pose(part.localPosition, part.localRotation)));
                    piece.Release(transform);
                }
            }
        }

        void Awake()
        {
            press.Bind();
            lathe.Bind();
            drill.Bind();
            cutterHome = models.LatheCutter.localPosition;
            quillHome = models.DrillQuill.localPosition;
            spindleHome = models.LatheRotor.localRotation;
            quillRotation = models.DrillQuill.localRotation;
        }

        void Update()
        {
            bool visible = !game.MultiplayerPrototype;
            if (press.root.gameObject.activeSelf != visible)
            {
                press.root.gameObject.SetActive(visible);
                lathe.root.gameObject.SetActive(visible);
                drill.root.gameObject.SetActive(visible);
            }
            if (!Working || accidentOperator != null) return;
            if (droppedPieces.Count > 0) RecoverDroppedPieces();
            if (running) return;
            running = true;
            StartCoroutine(RollStock());
            StartCoroutine(CutTeeth());
            StartCoroutine(DrillAndDeliver());
        }

        void RecoverDroppedPieces()
        {
            bool pickingUp = false;
            foreach (var (piece, drop) in droppedPieces)
            {
                if (!piece) continue;
                if (piece.IsLoose)
                    piece.Hold(drop.anchor, drop.grip.position, drop.grip.rotation, smoothPickup: true);
                piece.TickPickup(Time.deltaTime);
                pickingUp |= piece.PickingUp;
            }
            if (!pickingUp) droppedPieces.Clear();
        }

        void LateUpdate()
        {
            if (accidentOperator != null)
            {
                if (ShiftActive && !accidentOperator.Worker.Injured) Present(accidentOperator, null);
                return;
            }
            if (!Working) return;
            var player = CardboardRunner.Player;
            Present(press, player);
            Present(lathe, player);
            Present(drill, player);
        }

        void Present(Operator actor, CardboardRunner player)
        {
            if (actor.Interrupted) return;
            Quaternion glance = Quaternion.identity;
            if (player && !game.Pretending)
            {
                Vector3 eye = actor.root.position + Vector3.up * 1.5f;
                Vector3 toPlayer = player.transform.position + Vector3.up * 1.5f - eye;
                if (toPlayer.sqrMagnitude < NoticeDistance * NoticeDistance)
                {
                    if (Time.time >= actor.nextNotice && !FactoryCaptureNavigation.LineBlocked(eye, eye + toPlayer))
                    {
                        actor.lookUntil = Time.time + .95f;
                        actor.nextNotice = Time.time + 3.5f + actor.phase % 1f;
                    }
                    float blend = Mathf.Clamp01((actor.lookUntil - Time.time) * 5f) *
                        Mathf.Clamp01((Time.time - actor.lookUntil + .95f) * 6f);
                    Vector3 local = actor.root.InverseTransformDirection(toPlayer);
                    float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                    glance = Quaternion.Euler(0f, Mathf.Clamp(yaw, -65f, 65f) * blend, -4f * blend);
                }
            }
            actor.puppet.SetLocalPositionAndRotation(actor.offset, actor.workPose * glance);
            actor.puppet.localScale = actor.scale;
        }

        internal void ResetLine()
        {
            StopAllCoroutines();
            running = false;
            accidentOperator = null;
            accidentPiece = null;
            if (drillGesture) Destroy(drillGesture.gameObject);
            drillGesture = null;
            foreach (var actor in new[] { press, lathe, drill })
                if (actor.Worker && actor.Worker.Repair) actor.Worker.Repair.Remove();
            foreach (var piece in workpieces)
                if (piece) Destroy(piece.gameObject);
            workpieces.Clear();
            movingPieces.Clear();
            droppedPieces.Clear();
            foreach (var gear in output)
                if (gear && !gear.Packed) Destroy(gear.gameObject);
            output.Clear();
            flatStock.piece = cutStock.piece = null;
            flatStock.receiver = cutStock.receiver = null;
            models.AnimatePress(0f);
            models.LatheCutter.localPosition = cutterHome;
            models.LatheRotor.localRotation = spindleHome;
            models.DrillQuill.SetLocalPositionAndRotation(quillHome, quillRotation);
            ResetOperator(press, AtAisle(models.Stock.position), models.Stock.position);
            ResetOperator(lathe, transform.InverseTransformPoint(models.LatheOperator.position), models.LatheSocket.position);
            ResetOperator(drill, AtAisle(models.DrillSocket.position), models.DrillSocket.position);
        }

        void OnDisable()
        {
            if (running) ResetLine();
        }

        IEnumerator RollStock()
        {
            while (true)
            {
                yield return BeginCycle(press);
                yield return Walk(press, AtAisle(models.Stock.position));
                Face(press, models.Stock.position);
                var piece = FactoryProductionPiece.Create(transform, models.Stock.position, cardboard, edge, ink);
                workpieces.Add(piece);
                piece.Hold(models.Stock, Vector3.up * piece.HalfThickness, Quaternion.identity);
                yield return MovePiece(press, piece, press.hands, .38f);
                yield return Walk(press, AtAisle(models.Intake.position));
                Face(press, models.Intake.position);
                if (RollDefect())
                {
                    BeginAccident(press, piece);
                    piece.gameObject.name = "Rejected cardboard";
                    yield return MovePiece(press, piece, models.Intake, .25f, Vector3.right * .75f);
                    yield return PressAccident();
                    yield return WaitForRepair(press);
                    continue;
                }
                yield return MovePiece(press, piece, models.Intake, .46f);

                piece.Hold(transform, models.Intake.localPosition, Quaternion.identity);
                Vector3 intake = models.Intake.localPosition;
                Vector3 exit = models.OutfeedEnd.localPosition;
                Vector3 nip = models.Nip.localPosition;
                yield return Animate(press, (exit.z - intake.z) / 1.65f, t =>
                {
                    float z = Mathf.Lerp(intake.z, exit.z, t);
                    if (z >= nip.z && piece.Stage == ProductionPieceStage.Raw)
                        piece.SetStage(ProductionPieceStage.Flattened);
                    piece.transform.localPosition = new Vector3(0f, Mathf.Lerp(intake.y, nip.y,
                        Mathf.InverseLerp(nip.z - .6f, nip.z + .12f, z)), z);
                    models.AnimatePress(z - intake.z);
                    var feet = new Vector3(Aisle, 0f, z);
                    press.Move(feet, Time.deltaTime * WalkSpeed);
                    Face(press, piece.transform.position);
                    StepPose(press, t * 7f);
                });
                yield return MovePiece(press, piece, press.hands, .45f);
                yield return Walk(press, new Vector3(Aisle, 0f, 10.83f));
                yield return Give(press, piece, flatStock);
            }
        }

        IEnumerator CutTeeth()
        {
            while (true)
            {
                yield return BeginCycle(lathe);
                yield return Walk(lathe, new Vector3(Aisle, 0f, 12.03f));
                yield return Receive(lathe, flatStock);
                var piece = flatStock.piece;
                flatStock.piece = null;
                yield return Walk(lathe, transform.InverseTransformPoint(models.LatheOperator.position));
                Face(lathe, models.LatheSocket.position);
                yield return MovePiece(lathe, piece, models.LatheSocket, .56f, Vector3.up * piece.HalfThickness);
                models.LatheRotor.localRotation = spindleHome;
                bool rejected = RollDefect();
                if (rejected)
                {
                    BeginAccident(lathe, piece);
                    yield return LatheAccident();
                    yield return WaitForRepair(lathe);
                    continue;
                }
                yield return Animate(lathe, 2.35f, t =>
                {
                    models.LatheRotor.localRotation = spindleHome * Quaternion.Euler(0f, t * 950f, 0f);
                    float stroke = Mathf.Sin(Mathf.PI * Mathf.Repeat(t * 4f, 1f));
                    models.LatheCutter.localPosition = cutterHome + models.CutterTravel * stroke;
                    lathe.Pose(Vector3.zero, Quaternion.Euler(3f * stroke, 0f, -5f * stroke));
                });
                models.LatheCutter.localPosition = cutterHome;
                models.LatheRotor.localRotation = spindleHome;
                piece.SetStage(ProductionPieceStage.Toothed);
                yield return MovePiece(lathe, piece, lathe.hands, .45f);
                yield return Walk(lathe, new Vector3(Aisle, 0f, 15.85f));
                yield return Give(lathe, piece, cutStock);
            }
        }

        IEnumerator DrillAndDeliver()
        {
            while (true)
            {
                yield return BeginCycle(drill);
                yield return Walk(drill, new Vector3(Aisle, 0f, 17.05f));
                yield return Receive(drill, cutStock);
                var piece = cutStock.piece;
                cutStock.piece = null;
                yield return Walk(drill, AtAisle(models.DrillSocket.position));
                Face(drill, models.DrillSocket.position);
                yield return MovePiece(drill, piece, models.DrillSocket, .46f, Vector3.up * piece.HalfThickness);
                if (RollDefect())
                {
                    BeginAccident(drill, piece);
                    yield return DrillAccident(piece);
                    yield return WaitForRepair(drill);
                    continue;
                }
                yield return Animate(drill, 1.18f, t =>
                {
                    float depth = Mathf.Sin(Mathf.PI * t);
                    models.DrillQuill.localPosition = quillHome + Vector3.down * (.55f * depth);
                    models.DrillQuill.localRotation = quillRotation * Quaternion.Euler(0f, t * 980f, 0f);
                    drill.Pose(Vector3.zero, Quaternion.Euler(4f * depth, 0f, -6f * depth));
                    if (t >= .53f && piece.Stage != ProductionPieceStage.Finished)
                        piece.SetStage(ProductionPieceStage.Finished);
                });
                models.DrillQuill.SetLocalPositionAndRotation(quillHome, quillRotation);
                yield return MovePiece(drill, piece, drill.hands, .46f);
                yield return Walk(drill, AtAisle(intakeDrop.position));
                Face(drill, intakeDrop.position);
                float waited = 0f;
                yield return WaitAtStation(drill, () => CanDeliver() || waited >= 3f, dt => waited += dt);
                if (!CanDeliver())
                {
                    piece.gameObject.name = "Recycled cardboard";
                    yield return Discard(drill, piece);
                    continue;
                }
                yield return MovePiece(drill, piece, intakeDrop, .45f);
                yield return WaitAtStation(drill, () => true);
                var gear = game.CreateProductionGear(piece.transform.position, intakeDrop.rotation);
                output.Add(gear);
                workpieces.Remove(piece);
                Destroy(piece.gameObject);
            }
        }

        bool CanDeliver()
        {
            for (int i = output.Count - 1; i >= 0; i--)
            {
                var gear = output[i];
                if (!gear || !gear.gameObject.activeSelf || gear.Packed) output.RemoveAt(i);
                else if (gear.transform.position.y < transform.position.y - 5f)
                {
                    Destroy(gear.gameObject);
                    output.RemoveAt(i);
                }
            }
            return output.Count < OutputLimit;
        }

        bool RollDefect() => UnityEngine.Random.value < defectChance;

        void BeginAccident(Operator actor, FactoryProductionPiece piece)
        {
            accidentOperator = actor;
            accidentPiece = piece;
            if (actor.Worker.Repair) actor.Worker.Repair.Remove();
        }

        IEnumerator WaitForRepair(Operator actor)
        {
            if (accidentPiece)
            {
                workpieces.Remove(accidentPiece);
                accidentPiece.gameObject.SetActive(false);
                Destroy(accidentPiece.gameObject);
            }
            accidentPiece = null;
            actor.puppet.SetLocalPositionAndRotation(Vector3.down * .18f, Quaternion.Euler(0f, 0f, actor == drill ? -7f : 5f));
            actor.puppet.localScale = Vector3.one;
            FactoryWorkerRepair.Open(this, actor.Worker, actor.Sheet, cardboard, edge, actor == drill, actor == press);
            game.Toast("Line stopped. Fit a thick cardboard blank over the tear, then fasten it with the stapler.", 8f);
            yield return new WaitUntil(() => !actor.Worker.Injured);
        }

        internal void FinishRepair(FactoryWorkerRepair repair)
        {
            if (accidentOperator == null || accidentOperator.Worker.Repair != repair) return;
            accidentOperator.Pose(Vector3.zero, Quaternion.identity);
            accidentOperator = null;
            game.PlayCaptureSound("good");
            game.Toast("Worker patched. The line can run again.", 4f);
        }

        IEnumerator PressAccident()
        {
            Vector3 origin = press.root.position;
            Quaternion standing = press.root.rotation;
            Vector3 start = models.Intake.position - Vector3.up * .05f;
            Vector3 end = models.OutfeedEnd.position;
            const float Duration = 3.8f;
            var landing = end + transform.right * Aisle - Vector3.up * (end.y - origin.y);
            Quaternion flat = Quaternion.LookRotation(Vector3.up, transform.forward);
            yield return Animate(press, Duration, t =>
            {
                float time = t * Duration;
                Vector3 feet = FactoryProductionLine.SampleBeltRide(origin, start, end, landing, time, Duration);
                float lyingDown = Mathf.SmoothStep(0f, 1f, time / .35f);
                float squashed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.31f, .56f, t));
                models.AnimatePress(Mathf.Max(0f, time - .35f) * 1.65f);
                press.PoseAccident(feet, Quaternion.Slerp(standing, flat, lyingDown),
                    new Vector3(1f, Mathf.Lerp(1f, .68f, squashed), Mathf.Lerp(1f, .22f, squashed)));
            });
            yield return Animate(press, .68f, t => press.PoseAccident(
                Vector3.Lerp(landing, origin, t), Quaternion.Slerp(flat, standing, t),
                Vector3.Lerp(new Vector3(1f, .68f, .22f), Vector3.one, t)));
            press.Pose(Vector3.zero, Quaternion.identity);
        }

        IEnumerator LatheAccident()
        {
            Vector3 origin = lathe.root.position;
            Quaternion standing = lathe.root.rotation;
            Vector3 spindle = models.LatheSocket.position;
            Vector3 last = origin;
            Quaternion wound = standing;
            yield return Animate(lathe, 1.35f, t =>
            {
                float angle = 300f * t + 1570f * t * t;
                float snag = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .14f));
                models.LatheCutter.localPosition = cutterHome + models.CutterTravel * snag;
                models.LatheRotor.localRotation = spindleHome * Quaternion.Euler(0f, angle, 0f);
                Vector3 radial = FactoryProductionLine.SpindleOrbit(models.LatheRotor.up, transform.right, angle);
                float pull = Mathf.SmoothStep(0f, 1f, t * 4.5f);
                last = Vector3.Lerp(origin, spindle + radial, pull);
                wound = Quaternion.Slerp(standing, Quaternion.AngleAxis(angle, models.LatheRotor.up) * standing, pull);
                lathe.PoseAccident(last, wound, FactoryProductionLine.CrumpledScale(t * .65f));
            });
            models.LatheCutter.localPosition = cutterHome;
            models.LatheRotor.localRotation = spindleHome;
            yield return Animate(lathe, .95f, t =>
            {
                Vector3 position = Vector3.Lerp(last, origin, t) + Vector3.up * (1.1f * Mathf.Sin(Mathf.PI * t));
                lathe.PoseAccident(position, Quaternion.Slerp(wound, standing, t),
                    FactoryProductionLine.CrumpledScale(.65f * (1f - t)));
            });
            lathe.Pose(Vector3.zero, Quaternion.identity);
        }

        IEnumerator BeginCycle(Operator actor)
        {
            actor.pace = UnityEngine.Random.Range(.87f, 1.13f);
            float lean = UnityEngine.Random.Range(-6f, 6f);
            yield return Animate(actor, UnityEngine.Random.Range(.14f, .52f), t =>
                actor.Pose(Vector3.zero, Quaternion.Euler(4f * Mathf.Sin(Mathf.PI * t), 0f, lean * Mathf.Sin(Mathf.PI * t))));
        }

        IEnumerator DrillAccident(FactoryProductionPiece piece)
        {
            Vector3 start = drill.root.position + Vector3.up * .94f;
            Vector3 contact = models.DrillSocket.position + Vector3.up * .13f;
            Vector3 blankHome = piece.transform.localPosition;
            drillGesture = CardboardArt.Group("Hand under the drill", transform, Vector3.zero);
            var hand = FactoryWorkerRepair.CreatePalm(drillGesture, cardboard, drilled: false);
            var punched = FactoryWorkerRepair.CreatePalm(drillGesture, cardboard, drilled: true);
            punched.gameObject.SetActive(false);
            bool hit = false;
            yield return Animate(drill, 1.4f, t =>
            {
                float reach = Mathf.SmoothStep(0f, 1f, t / .32f) * (1f - Mathf.SmoothStep(0f, 1f, (t - .61f) / .39f));
                var palm = Vector3.Lerp(start, contact, reach);
                var horizontal = Vector3.ProjectOnPlane(contact - start, Vector3.up);
                var flat = Quaternion.LookRotation(Vector3.up, horizontal);
                drillGesture.SetPositionAndRotation(palm, Quaternion.Slerp(drill.root.rotation, flat, reach));
                piece.transform.localPosition = blankHome + Vector3.right * (.34f * Mathf.SmoothStep(0f, 1f, t / .30f));
                float depth = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.28f, .78f, t));
                models.DrillQuill.SetLocalPositionAndRotation(quillHome + Vector3.down * (.55f * depth),
                    quillRotation * Quaternion.Euler(0f, t * 980f, 0f));
                if (!hit && t >= .53f)
                {
                    hit = true;
                    hand.gameObject.SetActive(false);
                    punched.gameObject.SetActive(true);
                    game.PlayCaptureSound("impact");
                }
                float flinch = hit ? Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.53f, 1f, t)) : 0f;
                drill.Pose(Vector3.zero, Quaternion.Euler(8f * reach - 17f * flinch, 0f, 11f * flinch));
            });
            models.DrillQuill.SetLocalPositionAndRotation(quillHome, quillRotation);
            if (drillGesture) Destroy(drillGesture.gameObject);
            drillGesture = null;
        }

        IEnumerator Discard(Operator actor, FactoryProductionPiece piece)
        {
            var start = piece.transform.position;
            var rotation = piece.transform.rotation;
            var end = actor.root.position + actor.root.right * .85f + Vector3.up * .05f;
            piece.transform.SetParent(transform, true);
            movingPieces.Add(piece);
            yield return Animate(actor, .55f, t =>
            {
                var position = Vector3.Lerp(start, end, t) + Vector3.up * (.47f * Mathf.Sin(Mathf.PI * t));
                piece.transform.SetPositionAndRotation(position, rotation * Quaternion.Euler(80f * t, 0f, 130f * t));
            });
            movingPieces.Remove(piece);
            workpieces.Remove(piece);
            Destroy(piece.gameObject);
        }

        IEnumerator Give(Operator actor, FactoryProductionPiece piece, Handoff handoff)
        {
            yield return WaitAtStation(actor, () => handoff.receiver != null);
            Face(actor, handoff.receiver.root.position);
            yield return MovePiece(actor, piece, handoff.receiver.hands, .42f, receiver: handoff.receiver);
            handoff.piece = piece;
            handoff.receiver = null;
        }

        IEnumerator Receive(Operator actor, Handoff handoff)
        {
            Face(actor, actor.root.position - transform.forward);
            handoff.receiver = actor;
            yield return WaitAtStation(actor, () => handoff.piece);
        }

        IEnumerator WaitAtStation(Operator actor, Func<bool> ready, Action<float> onWait = null)
        {
            while (!CanWork(actor) || !ready())
            {
                if (CanWork(actor))
                {
                    float phase = Time.time * 2.3f + actor.phase;
                    actor.Pose(Vector3.up * (.012f * (1f + Mathf.Sin(phase))),
                        Quaternion.Euler(3f * Mathf.Sin(phase * .7f), 5f * Mathf.Sin(phase * .5f), 2f * Mathf.Cos(phase)));
                    onWait?.Invoke(Time.deltaTime);
                }
                yield return null;
            }
        }

        IEnumerator MovePiece(Operator actor, FactoryProductionPiece piece, Transform destination, float seconds,
            Vector3 offset = default, Operator receiver = null)
        {
            var start = piece.transform.position;
            var rotation = piece.transform.rotation;
            piece.transform.SetParent(transform, true);
            movingPieces.Add(piece);
            yield return Animate(actor, seconds, t =>
            {
                float step = Mathf.SmoothStep(0f, 1f, t);
                var position = Vector3.Lerp(start, destination.TransformPoint(offset), step);
                position.y += Mathf.Sin(t * Mathf.PI) * .19f;
                piece.transform.SetPositionAndRotation(position, Quaternion.Slerp(rotation, destination.rotation, step));
            }, receiver);
            movingPieces.Remove(piece);
            piece.Hold(destination, offset, Quaternion.identity);
        }

        IEnumerator Walk(Operator actor, Vector3 destination)
        {
            float steps = 0f, blocked = 0f;
            float speed = WalkSpeed * actor.pace;
            destination.y = actor.root.localPosition.y;
            float timeLeft = Vector3.Distance(actor.root.localPosition, destination) / speed + 2.5f;
            while (timeLeft > 0f)
            {
                if (CanWork(actor))
                {
                    Vector3 start = actor.root.localPosition;
                    destination.y = start.y;
                    Vector3 direction = destination - start;
                    if (direction.sqrMagnitude < .04f * .04f) break;
                    float dt = Mathf.Min(.05f, Time.deltaTime);
                    Vector3 target = destination;
                    if (blocked > .22f)
                    {
                        // Step sideways around a player or prop, then head back to the aisle.
                        Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
                        target = start + direction.normalized * .45f + side * (blocked < .9f ? .8f : -.8f);
                    }
                    actor.Move(target, speed * dt);
                    Vector3 movement = actor.root.localPosition - start;
                    movement.y = 0f;
                    blocked = Vector3.Dot(movement, direction.normalized) > dt * speed * .75f ? 0f : blocked + dt;
                    steps += movement.magnitude * 1.3f;
                    StepPose(actor, steps);
                    Face(actor, transform.TransformPoint(destination));
                    timeLeft -= dt;
                }
                yield return null;
            }
            actor.Pose(Vector3.zero, Quaternion.identity);
        }

        Vector3 AtAisle(Vector3 world) => new Vector3(Aisle, 0f, transform.InverseTransformPoint(world).z);

        static void ResetOperator(Operator actor, Vector3 feet, Vector3 look)
        {
            actor.Move(feet, 0f, reset: true);
            Face(actor, look);
            actor.nextNotice = actor.lookUntil = 0f;
            actor.Pose(Vector3.zero, Quaternion.identity);
            actor.puppet.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            actor.puppet.localScale = Vector3.one;
        }

        static void StepPose(Operator actor, float steps)
        {
            float step = steps * Mathf.PI * 2f;
            actor.Pose(Vector3.up * (.045f * Mathf.Abs(Mathf.Sin(step))),
                Quaternion.Euler(0f, 0f, 4f * Mathf.Sin(step)));
        }

        static void Face(Operator actor, Vector3 look)
        {
            var direction = Vector3.ProjectOnPlane(look - actor.root.position, Vector3.up);
            if (direction.sqrMagnitude > .001f) actor.root.rotation = Quaternion.LookRotation(direction);
        }

        IEnumerator Animate(Operator actor, float duration, Action<float> sample, Operator receiver = null)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (CanWork(actor) && (receiver == null || !receiver.Interrupted))
                {
                    elapsed += Mathf.Min(.05f, Time.deltaTime) * actor.pace;
                    sample(Mathf.Clamp01(elapsed / duration));
                }
                yield return null;
            }
        }
    }
}
