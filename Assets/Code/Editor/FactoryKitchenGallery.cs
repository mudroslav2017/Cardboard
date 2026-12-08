using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    public static partial class FactoryKitchenInstaller
    {
        const string GalleryRoom = "Staff gallery kitchen and dining room";
        const float RoomWest = -13.6f, RoomEast = 10.1f, RoomFront = 6.2f, RoomBack = -6.25f;
        const float DoorX = -3.02f, DoorHalfWidth = 1.15f;

        public static void MoveToStaffGalleryBatch()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            MoveOpenKitchen();
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save the staff gallery kitchen.");
        }

        [MenuItem("Cardboard/Move kitchen to staff gallery")]
        static void MoveOpenKitchen()
        {
            var game = Object.FindAnyObjectByType<CardboardFactoryGame>();
            if (EditorApplication.isPlayingOrWillChangePlaymode || !game || !game.kitchen || !game.kitchen.Service)
                throw new InvalidOperationException("Open FactoryShift with its baked kitchen in Edit Mode.");
            MoveToStaffGallery(game.kitchen);
            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        }

        static void MoveToStaffGallery(FactoryKitchen kitchen)
        {
            var deck = kitchen.game.GetComponentsInChildren<BoxCollider>()
                .FirstOrDefault(collider => collider.name == "Staff gallery deck");
            if (!deck) return;

            var root = kitchen.transform;
            var gallery = deck.transform.parent;
            var room = gallery.Find(GalleryRoom);
            if (room && root.parent == room) return;
            var topMaterials = root.Find("Laminated worktop").GetComponent<Renderer>().sharedMaterials;
            Material paper = GalleryPaper("GalleryTable", "E2C59B");
            Material floorboard = GalleryPaper("GalleryFloorboard", "B39270");
            Material edge = topMaterials[1];
            Material kraft = root.Find("Recessed drawer front").GetComponent<Renderer>().sharedMaterial;
            Material floorPaper = deck.GetComponent<Renderer>().sharedMaterial;

            if (!room)
            {
                var hall = gallery.parent;
                room = Node(gallery, GalleryRoom, new Vector3(0, gallery.InverseTransformPoint(deck.bounds.max).y, -31.25f));
                BuildGalleryRoom(room, hall, paper, edge, floorPaper, floorboard);
            }

            root.SetParent(room, false);
            root.localPosition = Vector3.zero;
            var benchParts = new HashSet<string>
            {
                "Worktop support", "Laminated worktop", "Lower folded shelf", "Apron", "Back rail", "Folded cabinet post",
                "Copper bracket", "Dark floor shoe", "Shelf brace", "Recessed drawer front", "Drawer pull",
                "Apron rivet", "Stack of spare bowls"
            };
            foreach (var child in root.Cast<Transform>().Where(child => benchParts.Contains(child.name)).ToArray())
                Object.DestroyImmediate(child.gameObject);

            var counters = Node(root, "Cardboard work surfaces", Vector3.zero);
            WorkSurface(counters, "Cooking counter", new Vector3(-9.75f, 0, 5.45f), 7.45f, 1.38f, .95f, paper, edge);
            WorkSurface(counters, "Spare cooking counter", new Vector3(-9.75f, 0, -5.48f), 7.45f, 1.33f, .95f, paper, edge);
            WorkSurface(counters, "Preparation island", new Vector3(-9.75f, 0, -.18f), 2.62f, 4.65f, .95f, paper, edge);
            WorkSurface(counters, "Stock cabinet", new Vector3(-12.85f, 0, 2.7f), 1.03f, 2.3f, .95f, paper, edge);
            WorkSurface(counters, "Supply shelf", new Vector3(-12.85f, 0, -2.7f), 1.03f, 2.65f, .47f, paper, edge);
            WorkSurface(counters, "End of serving counter", new Vector3(-5.45f, 0, -3.72f), 1.16f, 1.98f, 1.045f, paper, edge);

            MoveStation(root, "Board stand", new Vector3(-9.75f, .98f, -1.78f),
                "Carryable cutting board", "Prep dock", "Kitchen knife", "Knife rack");
            root.Find("Kitchen peeler").localPosition = new Vector3(-9.15f, .96f, -1.38f);
            MoveStation(root, "Rat stock", new Vector3(-12.85f, 1.014f, 2.7f));
            MoveStation(root, "Potato box", new Vector3(-12.85f, .60f, -2.7f));
            Object.DestroyImmediate(root.Find("Potato crate stand").gameObject);

            MoveStation(root, "Stove", new Vector3(-10.2f, 1.035f, 5.45f),
                "Pan rest", "Carryable frying pan", "Coals", "Burner switch", "Spatula", "Frying spatula",
                "Smoke from scorched pieces");
            MoveStation(root, "Open stockpot", new Vector3(-7.23f, .985f, 5.45f),
                "Stockpot rest", "Stockpot trivet", "Soup burner", "Soup burner coals", "Stockpot seat");
            MoveStation(root, "Soup ladle rest", new Vector3(-5.45f, 1.09f, -3.65f), "Soup ladle");
            root.Find("Scrap bin").localPosition = new Vector3(-12.94f, .01f, -.62f);
            root.Find("Kitchen work light").localPosition = new Vector3(-9.5f, 3.1f, 2.9f);

            var serving = root.Find("Soup serving counter");
            serving.SetLocalPositionAndRotation(new Vector3(-5.45f, 0, .74f), Quaternion.Euler(0, -90, 0));
            serving.Find("Worktop").GetComponent<Renderer>().sharedMaterial = paper;
            Rim(serving, "Serving worktop edge", 1.048f, 3.84f, 1.16f, edge);
            var stovePaper = root.Find("Stove").GetComponent<Renderer>().sharedMaterial;
            DisplayHob(counters, new Vector3(-12.31f, .95f, 5.44f), false, paper, stovePaper);
            foreach (float x in new[] { -12.05f, -9.75f, -7.45f })
                DisplayHob(counters, new Vector3(x, .95f, -5.48f), true, paper, stovePaper);
            foreach (float z in new[] { -.94f, -.24f, .46f })
                Shape(root, PrimitiveType.Cylinder, "Stacked serving plate", new Vector3(-5.45f, 1.085f, z), new Vector3(.32f, .029f, .32f), kraft, false);

            var seats = new List<Transform>();
            var trays = new List<Transform>();
            foreach (Transform table in room.Find("Dining tables"))
                for (int i = 1; i <= 3; i++)
                {
                    var place = table.Find("Dining place " + i);
                    seats.Add(place);
                    trays.Add(place.Find("Tray spot"));
                }
            kitchen.Service.SetGalleryDining(room.Find("Staff gallery kitchen deck").GetComponent<BoxCollider>(),
                seats.ToArray(), trays.ToArray());
        }

        static void MoveStation(Transform root, string anchor, Vector3 destination, params string[] followers)
        {
            var station = root.Find(anchor);
            Vector3 offset = destination - station.localPosition;
            station.localPosition = destination;
            foreach (string follower in followers)
                root.Find(follower).localPosition += offset;
        }

        static Material GalleryPaper(string name, string color)
        {
            var material = Paint(name, color, "Table_Top.png");
            material.SetTextureOffset("_BaseMap", new Vector2(.05f, .09f));
            material.SetTextureScale("_BaseMap", new Vector2(.34f, .81f));
            EditorUtility.SetDirty(material);
            return material;
        }

        static void BuildGalleryRoom(Transform room, Transform hall, Material paper, Material edge, Material floorPaper, Material floorboard)
        {
            float width = RoomEast - RoomWest;
            float center = (RoomWest + RoomEast) * .5f;
            float depth = RoomFront - RoomBack + .229f;
            Box(room, "Staff gallery kitchen deck", new Vector3(center, -.11f, RoomBack + depth * .5f),
                new Vector3(width, .22f, depth), floorPaper);

            var planks = Node(room, "Staggered cardboard floorboards", Vector3.zero);
            const int rows = 18;
            float rowDepth = (RoomFront - RoomBack) / rows;
            for (int row = 0; row < rows; row++)
            {
                float left = RoomWest;
                while (left < RoomEast - .02f)
                {
                    float length = Mathf.Min(RoomEast - left, left == RoomWest ? 2f + row % 3 * 1.2f : 5f);
                    Box(planks, "Floorboard", new Vector3(left + length * .5f, .001f, RoomBack + (row + .5f) * rowDepth),
                        new Vector3(length - .015f, .008f, rowDepth - .012f), floorboard, false);
                    left += length;
                }
            }

            var walls = Node(room, "Folded cardboard walls", Vector3.zero);
            const float height = 2.85f;
            Material wallPaper = hall.Cast<Transform>().First(node => node.name == "Cardboard wall sheet" &&
                Mathf.Abs(node.localPosition.z + 25.05f) < .02f).GetComponent<Renderer>().sharedMaterial;
            Wall("Back wall", center, RoomBack, width - .22f, .22f);
            Wall("Left wall", RoomWest, (RoomFront + RoomBack) * .5f, .22f, RoomFront - RoomBack);
            Wall("Right wall", RoomEast, (RoomFront + RoomBack) * .5f, .22f, RoomFront - RoomBack);

            // Open the existing dispatch wall at the landing of the main gallery stairs.
            foreach (var panel in hall.Cast<Transform>().Where(node => node.name == "Cardboard wall sheet" &&
                Mathf.Abs(node.localPosition.z + 25.05f) < .02f && node.localPosition.y < 3f).ToArray())
            {
                Vector3 p = panel.localPosition, scale = panel.localScale;
                float left = p.x - scale.x * .5f, right = p.x + scale.x * .5f;
                if (right <= DoorX - DoorHalfWidth || left >= DoorX + DoorHalfWidth) continue;
                if (p.x < DoorX)
                    right = DoorX - DoorHalfWidth;
                else
                    left = DoorX + DoorHalfWidth;
                panel.localPosition = new Vector3((left + right) * .5f, p.y, p.z);
                panel.localScale = new Vector3(right - left, scale.y, scale.z);
            }
            Box(walls, "Doorway lower wall", new Vector3(DoorX, -.96f, RoomFront), new Vector3(DoorHalfWidth * 2f, 1.92f, .37f), wallPaper);
            Box(walls, "Doorway header", new Vector3(DoorX, 2.90f, RoomFront), new Vector3(DoorHalfWidth * 2f, .76f, .37f), wallPaper);
            foreach (float side in new[] { -1f, 1f })
                Box(walls, "Folded doorway jamb", new Vector3(DoorX + side * DoorHalfWidth, 1.25f, RoomFront),
                    new Vector3(.16f, 2.5f, .45f), paper);

            var dining = Node(room, "Dining tables", Vector3.zero);
            int tableNumber = 0;
            foreach (float z in new[] { 2.93f, -1.96f })
                foreach (float x in new[] { -.68f, 6.19f })
                {
                    var table = Node(dining, "Dining table " + ++tableNumber, new Vector3(x, 0, z));
                    WorkSurface(table, "Laminated dining tabletop", Vector3.zero, 4.96f, 1.95f, .93f, paper, edge);
                    foreach (float side in new[] { -1f, 1f })
                        for (int seat = 0; seat < 3; seat++)
                        {
                            float seatX = (seat - 1) * 1.56f;
                            var stool = Node(table, "Round cardboard stool", new Vector3(seatX, 0, side * 1.51f));
                            Shape(stool, PrimitiveType.Cylinder, "Rolled cardboard base", new Vector3(0, .23f, 0),
                                new Vector3(.54f, .23f, .54f), edge, false);
                            Shape(stool, PrimitiveType.Cylinder, "Kraft seat", new Vector3(0, .48f, 0),
                                new Vector3(.72f, .045f, .72f), paper, false);
                        }
                    for (int i = 1; i <= 3; i++)
                    {
                        float side = i == 2 ? 1f : -1f;
                        var seat = Node(table, "Dining place " + i, new Vector3((i - 2) * 1.56f, 0, side * 1.46f));
                        seat.localRotation = Quaternion.Euler(0, side > 0 ? 180 : 0, 0);
                        Node(seat, "Tray spot", new Vector3(0, .934f, .87f));
                    }
                }

            foreach (float x in new[] { -10f, -2f, 6.3f })
                foreach (float z in new[] { -3.4f, 2.5f })
                {
                    var lamp = Node(room, "Warm staff gallery light", new Vector3(x, 3.35f, z)).gameObject.AddComponent<Light>();
                    lamp.type = LightType.Point;
                    lamp.color = new Color(1f, .85f, .65f);
                    lamp.intensity = 7f;
                    lamp.range = 8f;
                }

            void Wall(string name, float x, float z, float sizeX, float sizeZ)
            {
                Box(walls, name, new Vector3(x, height * .5f, z), new Vector3(sizeX, height, sizeZ), wallPaper);
                float end = sizeX > sizeZ ? -1f : 1f;
                Box(walls, "Exposed corrugated wall edge", new Vector3(x, height, z),
                    new Vector3(sizeX + .035f * end, .084f, sizeZ + .035f), edge, false);
                Box(walls, "Folded wall cap", new Vector3(x, height + .052f, z),
                    new Vector3(sizeX + .056f * end, .024f, sizeZ + .056f), paper, false);
            }
        }

        static void WorkSurface(Transform parent, string name, Vector3 position, float width, float depth, float height, Material paper, Material edge)
        {
            var table = Node(parent, name, position);
            Box(table, "Laminated board", new Vector3(0, height - .065f, 0), new Vector3(width, .13f, depth), paper);
            Rim(table, "Folded cardboard rim", height, width, depth, edge);
            foreach (float x in new[] { -.43f, .43f })
                foreach (float z in new[] { -.40f, .40f })
                    Box(table, "Folded table leg", new Vector3(width * x, (height - .13f) * .5f, depth * z),
                        new Vector3(.16f, height - .13f, .16f), edge);
        }

        static void Rim(Transform table, string name, float y, float width, float depth, Material edge)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Box(table, name, new Vector3(side * ((width - .046f) * .5f + .012f), y - .045f, 0),
                    new Vector3(.046f, .114f, depth - .072f), edge, false);
                Box(table, name, new Vector3(0, y - .045f, side * ((depth - .046f) * .5f + .012f)),
                    new Vector3(width + .024f, .114f, .046f), edge, false);
            }
        }

        static void DisplayHob(Transform parent, Vector3 position, bool fourRings, Material paper, Material steel)
        {
            var hob = Node(parent, "Spare cardboard hob", position);
            Box(hob, "Dark hob frame", new Vector3(0, .055f, 0), new Vector3(.84f, .11f, .84f), steel, false);
            Box(hob, "Kraft hob face", new Vector3(0, .115f, 0), new Vector3(.74f, .025f, .74f), paper, false);
            if (fourRings)
                foreach (float x in new[] { -.17f, .17f })
                    foreach (float z in new[] { -.17f, .17f })
                        Ring(x, z, .25f);
            else
                Ring(0, 0, .50f);

            void Ring(float x, float z, float diameter)
            {
                Shape(hob, PrimitiveType.Cylinder, "Burner ring", new Vector3(x, .133f, z),
                    new Vector3(diameter, .013f, diameter), steel, false);
                Shape(hob, PrimitiveType.Cylinder, "Cardboard burner center", new Vector3(x, .147f, z),
                    new Vector3(diameter * .69f, .004f, diameter * .69f), paper, false);
            }
        }
    }
}
