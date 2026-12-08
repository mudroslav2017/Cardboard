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

        [SerializeField] CardboardFactoryGame game;
        [SerializeField] FactoryCraneJob crane;
        [SerializeField] FactoryProductionModels models;
        [SerializeField] Material cardboard, edge, ink;
        [SerializeField] Transform intakeDrop;
        [SerializeField] Operator press, lathe, drill;

        [Serializable]
        sealed class Operator
        {
            public Transform root, puppet, hands;
            CharacterController controller;
            CardboardRunner worker;
            FactoryWorkerImpact reaction;
            FactorySoakedCardboard wet;

            internal bool Interrupted => worker && worker.IsTackDown || reaction && reaction.Reacting || wet && wet.IsWet;

            internal void Bind()
            {
                controller = root.GetComponent<CharacterController>();
                worker = root.GetComponent<CardboardRunner>();
                reaction = root.GetComponent<FactoryWorkerImpact>();
                wet = root.GetComponent<FactorySoakedCardboard>();
            }

            internal void Move(Vector3 feet, bool reset)
            {
                var world = root.parent.TransformPoint(feet);
                if (reset && worker) worker.PlaceAtWorkAnchor(world, true);
                else if (controller && controller.enabled)
                    controller.Move(Vector3.ClampMagnitude(world - root.position, Time.deltaTime * 4.5f));
                else root.position = world;
            }
        }

        sealed class Handoff
        {
            public Transform receivingHands;
            public FactoryProductionPiece piece;
        }

        readonly Handoff flatStock = new Handoff();
        readonly Handoff cutStock = new Handoff();
        readonly HashSet<FactoryProductionPiece> workpieces = new HashSet<FactoryProductionPiece>();
        readonly List<FactoryPhysicsProp> output = new List<FactoryPhysicsProp>(OutputLimit);
        Vector3 cutterHome, quillHome;
        Quaternion spindleHome, quillRotation;
        bool running;

        bool Working => !game.MultiplayerPrototype && !game.MenuActive && !game.FilmActive &&
            !game.CaptureActive && !game.Ended && !press.Interrupted && !lathe.Interrupted && !drill.Interrupted &&
            CardboardRunner.Player && crane.InHall(CardboardRunner.Player.transform.position);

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
            if (running || !Working) return;
            running = true;
            StartCoroutine(RollStock());
            StartCoroutine(CutTeeth());
            StartCoroutine(DrillAndDeliver());
        }

        internal void ResetLine()
        {
            StopAllCoroutines();
            running = false;
            foreach (var piece in workpieces)
                if (piece) Destroy(piece.gameObject);
            workpieces.Clear();
            foreach (var gear in output)
                if (gear && !gear.Packed) Destroy(gear.gameObject);
            output.Clear();
            flatStock.piece = cutStock.piece = null;
            flatStock.receivingHands = cutStock.receivingHands = null;
            models.AnimatePress(0f);
            models.LatheCutter.localPosition = cutterHome;
            models.LatheRotor.localRotation = spindleHome;
            models.DrillQuill.SetLocalPositionAndRotation(quillHome, quillRotation);
            PoseOperator(press, AtAisle(models.Stock.position), models.Stock.position, reset: true);
            PoseOperator(lathe, transform.InverseTransformPoint(models.LatheOperator.position), models.LatheSocket.position, reset: true);
            PoseOperator(drill, AtAisle(models.DrillSocket.position), models.DrillSocket.position, reset: true);
        }

        void OnDisable()
        {
            if (running) ResetLine();
        }

        IEnumerator RollStock()
        {
            while (true)
            {
                yield return Walk(press, AtAisle(models.Stock.position));
                Face(press, models.Stock.position);
                var piece = FactoryProductionPiece.Create(transform, models.Stock.position, cardboard, edge, ink);
                workpieces.Add(piece);
                yield return MovePiece(piece, press.hands, .38f);
                yield return Walk(press, AtAisle(models.Intake.position));
                Face(press, models.Intake.position);
                yield return MovePiece(piece, models.Intake, .46f);

                piece.Hold(transform, models.Intake.localPosition, Quaternion.identity);
                Vector3 intake = models.Intake.localPosition;
                Vector3 exit = models.OutfeedEnd.localPosition;
                Vector3 nip = models.Nip.localPosition;
                yield return Animate((exit.z - intake.z) / 1.65f, t =>
                {
                    float z = Mathf.Lerp(intake.z, exit.z, t);
                    if (z >= nip.z && piece.Stage == ProductionPieceStage.Raw)
                        piece.SetStage(ProductionPieceStage.Flattened);
                    piece.transform.localPosition = new Vector3(0f, Mathf.Lerp(intake.y, nip.y,
                        Mathf.InverseLerp(nip.z - .6f, nip.z + .12f, z)), z);
                    models.AnimatePress(z - intake.z);
                    var feet = new Vector3(Aisle, 0f, z);
                    PoseOperator(press, feet, piece.transform.position, t * 7f);
                });
                yield return MovePiece(piece, press.hands, .45f);
                yield return Walk(press, new Vector3(Aisle, 0f, 10.83f));
                yield return Give(piece, flatStock);
            }
        }

        IEnumerator CutTeeth()
        {
            while (true)
            {
                yield return Walk(lathe, new Vector3(Aisle, 0f, 12.03f));
                yield return Receive(lathe, flatStock);
                var piece = flatStock.piece;
                flatStock.piece = null;
                yield return Walk(lathe, transform.InverseTransformPoint(models.LatheOperator.position));
                Face(lathe, models.LatheSocket.position);
                yield return MovePiece(piece, models.LatheSocket, .56f, Vector3.up * piece.HalfThickness);
                models.LatheRotor.localRotation = spindleHome;
                yield return Animate(2.35f, t =>
                {
                    models.LatheRotor.localRotation = spindleHome * Quaternion.Euler(0f, t * 950f, 0f);
                    float stroke = Mathf.Sin(Mathf.PI * Mathf.Repeat(t * 4f, 1f));
                    models.LatheCutter.localPosition = cutterHome + models.CutterTravel * stroke;
                    lathe.puppet.localRotation = Quaternion.Euler(0f, 0f, -5f * stroke);
                });
                models.LatheCutter.localPosition = cutterHome;
                piece.SetStage(ProductionPieceStage.Toothed);
                yield return MovePiece(piece, lathe.hands, .45f);
                yield return Walk(lathe, new Vector3(Aisle, 0f, 15.85f));
                yield return Give(piece, cutStock);
            }
        }

        IEnumerator DrillAndDeliver()
        {
            while (true)
            {
                yield return Walk(drill, new Vector3(Aisle, 0f, 17.05f));
                yield return Receive(drill, cutStock);
                var piece = cutStock.piece;
                cutStock.piece = null;
                yield return Walk(drill, AtAisle(models.DrillSocket.position));
                Face(drill, models.DrillSocket.position);
                yield return MovePiece(piece, models.DrillSocket, .46f, Vector3.up * piece.HalfThickness);
                yield return Animate(1.18f, t =>
                {
                    float depth = Mathf.Sin(Mathf.PI * t);
                    models.DrillQuill.localPosition = quillHome + Vector3.down * (.55f * depth);
                    models.DrillQuill.localRotation = quillRotation * Quaternion.Euler(0f, t * 980f, 0f);
                    drill.puppet.localRotation = Quaternion.Euler(0f, 0f, -6f * depth);
                    if (t >= .53f && piece.Stage != ProductionPieceStage.Finished)
                        piece.SetStage(ProductionPieceStage.Finished);
                });
                yield return MovePiece(piece, drill.hands, .46f);
                yield return Walk(drill, AtAisle(intakeDrop.position));
                Face(drill, intakeDrop.position);
                yield return new WaitUntil(CanDeliver);
                yield return MovePiece(piece, intakeDrop, .45f);
                var gear = game.CreateProductionGear(piece.transform.position, intakeDrop.rotation);
                output.Add(gear);
                workpieces.Remove(piece);
                Destroy(piece.gameObject);
            }
        }

        bool CanDeliver()
        {
            if (!Working) return false;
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

        IEnumerator Give(FactoryProductionPiece piece, Handoff handoff)
        {
            yield return new WaitUntil(() => Working && handoff.receivingHands && !handoff.piece);
            yield return MovePiece(piece, handoff.receivingHands, .42f);
            handoff.piece = piece;
            handoff.receivingHands = null;
        }

        IEnumerator Receive(Operator actor, Handoff handoff)
        {
            Face(actor, actor.root.position - transform.forward);
            handoff.receivingHands = actor.hands;
            yield return new WaitUntil(() => Working && handoff.piece);
        }

        IEnumerator MovePiece(FactoryProductionPiece piece, Transform destination, float seconds, Vector3 offset = default)
        {
            var start = piece.transform.position;
            var rotation = piece.transform.rotation;
            piece.transform.SetParent(transform, true);
            yield return Animate(seconds, t =>
            {
                float step = Mathf.SmoothStep(0f, 1f, t);
                var position = Vector3.Lerp(start, destination.TransformPoint(offset), step);
                position.y += Mathf.Sin(t * Mathf.PI) * .19f;
                piece.transform.SetPositionAndRotation(position, Quaternion.Slerp(rotation, destination.rotation, step));
            });
            piece.Hold(destination, offset, Quaternion.identity);
        }

        IEnumerator Walk(Operator actor, Vector3 destination)
        {
            Vector3 start = actor.root.localPosition;
            Vector3 movement = destination - start;
            float distance = movement.magnitude;
            if (distance < .02f) yield break;
            var look = transform.TransformPoint(destination) + transform.TransformDirection(movement);
            yield return Animate(distance / WalkSpeed, t =>
                PoseOperator(actor, Vector3.Lerp(start, destination, t), look, t * distance * 1.3f));
            actor.puppet.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        Vector3 AtAisle(Vector3 world) => new Vector3(Aisle, 0f, transform.InverseTransformPoint(world).z);

        static void PoseOperator(Operator actor, Vector3 feet, Vector3 look, float steps = 0f, bool reset = false)
        {
            actor.Move(feet, reset);
            Face(actor, look);
            float step = steps * Mathf.PI * 2f;
            actor.puppet.SetLocalPositionAndRotation(Vector3.up * (.045f * Mathf.Abs(Mathf.Sin(step))),
                Quaternion.Euler(0f, 0f, 4f * Mathf.Sin(step)));
        }

        static void Face(Operator actor, Vector3 look)
        {
            var direction = Vector3.ProjectOnPlane(look - actor.root.position, Vector3.up);
            if (direction.sqrMagnitude > .001f) actor.root.rotation = Quaternion.LookRotation(direction);
        }

        IEnumerator Animate(float duration, Action<float> sample)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (Working)
                {
                    elapsed += Mathf.Min(.05f, Time.deltaTime);
                    sample(Mathf.Clamp01(elapsed / duration));
                }
                yield return null;
            }
        }
    }
}
