using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    internal static class FactoryPropModels
    {
        const string Source = "Assets/Game_Assets/Cardboard/";
        const string AtlasMaterial = "Sewer/RatHunt/Sewerage Props.mat";
        const string GrabberSource = "Grabber/Sewerage_Grabber.fbx";
        const string GrabberJaws = "Grabber/Grabber Jaws.asset";
        internal const uint SewerLight = 1u << 3;
        internal const uint FirstPersonLight = 1 | SewerLight;

        internal static void Pipe(Transform parent, int index)
        {
            bool broken = index % 3 == 2;
            Place(parent, broken ? "Broken pipe model" : "Intact pipe model",
                broken ? "Rat_Bustpipe/busterpipe.fbx" : "Rat_Ripe/pipe.fbx",
                broken ? "Rat_Bustpipe/Materials/M_bustedpipe_Base.mat" : "Rat_Ripe/Materials/M_pipe_Base.mat",
                // Place the front rim at the rat's existing emergence point.
                broken ? new Vector3(-3.2695f, 1.1545f, 3.759f) : new Vector3(-3.1588f, 1.1465f, 3.6315f),
                new Vector3(0, .33f, .012f), broken ? .64f : .74f, Quaternion.identity, SewerLight);
        }

        internal static void Droppings(Transform parent, Vector3 approach)
        {
            var rotation = Quaternion.Inverse(parent.rotation) *
                Quaternion.LookRotation(Vector3.ProjectOnPlane(approach, Vector3.up)) * Quaternion.Euler(0, 90, 0);
            Place(parent, "Droppings model", "Poop/poop.fbx", "Poop/Materials/M_poop_Base.mat",
                new Vector3(-3.1588f, .2369f, 2.6598f), new Vector3(0, .002f, 0), .059f, rotation, SewerLight);
        }

        internal static void Basket(Transform parent)
        {
            // The handle runs left to right and the bottom sits below the carried rats.
            Place(parent, "Basket model", "Busket/Sewerage_Busket.fbx", AtlasMaterial,
                new Vector3(.001f, .056f, .8035f), new Vector3(0, -.047f, 0),
                1.28f, Quaternion.identity, FirstPersonLight, firstPerson: true);
        }

        internal static void Grabber(FactoryRatHunt hunt)
        {
            var rotation = Quaternion.LookRotation(new Vector3(-.23f, .11f, 1)) *
                Quaternion.LookRotation(Vector3.right, Vector3.back);
            var model = Place(hunt.grabber, "Grabber model", GrabberSource, AtlasMaterial,
                new Vector3(.050f, .397f, .4333f), new Vector3(.007f, -.027f, .089f),
                1.28f, rotation, FirstPersonLight, firstPerson: true);
            model.Find("Grabber_Hand").name = "Grabber body";
            var claws = model.Find("Grabber_Claws");
            var left = AssetDatabase.LoadAssetAtPath<Mesh>(Source + GrabberJaws);
            var right = AssetDatabase.LoadAllAssetRepresentationsAtPath(Source + GrabberJaws).OfType<Mesh>().Single();
            hunt.leftJaw = Jaw("Left jaw", .368f, left);
            hunt.rightJaw = Jaw("Right jaw", .499f, right);
            Object.DestroyImmediate(claws.gameObject);

            Transform Jaw(string name, float hingeZ, Mesh mesh)
            {
                var art = Object.Instantiate(claws.gameObject, claws.parent, false);
                art.name = name;
                art.GetComponent<MeshFilter>().sharedMesh = mesh;
                var pivot = new GameObject(name + " pivot").transform;
                pivot.SetParent(hunt.grabber, false);
                pivot.position = model.parent.TransformPoint(new Vector3(.001f, -.089f, hingeZ));
                art.transform.SetParent(pivot, true);
                return pivot;
            }
        }

        internal static void Mines(FactoryTackYard yard)
        {
            var mines = new SerializedObject(yard).FindProperty("mines");
            for (int i = 0; i < mines.arraySize; i++)
                Mine((Component)mines.GetArrayElementAtIndex(i).objectReferenceValue);
        }

        static void Mine(Component mine)
        {
            var data = new SerializedObject(mine);
            var spike = data.FindProperty("spike");
            var oldSpike = (Transform)spike.objectReferenceValue;
            if (oldSpike.name == "Mine safety hinge") return;

            var model = Place(mine.transform, "Mine model", "Mina/Bomb.fbx", AtlasMaterial,
                new Vector3(0, -.02221f, 0), new Vector3(0, -.039f, 0), .98f, Quaternion.identity, 1);
            var point = model.Find("Bomb_Part");
            var hinge = new GameObject("Mine safety hinge").transform;
            hinge.SetParent(mine.transform, false);
            hinge.position = point.position;
            point.SetParent(hinge, true);
            hinge.localRotation = oldSpike.localRotation;
            spike.objectReferenceValue = hinge;
            data.ApplyModifiedPropertiesWithoutUndo();

            Object.DestroyImmediate(oldSpike.gameObject);
            Object.DestroyImmediate(mine.transform.Find("Layered cardboard tack cap").gameObject);
            Object.DestroyImmediate(mine.transform.Find("Corrugated cap edge").gameObject);
        }

        static Transform Place(Transform parent, string name, string modelPath, string materialPath,
            Vector3 sourceAnchor, Vector3 destination, float scale, Quaternion rotation, uint lights,
            bool firstPerson = false)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Source + modelPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(Source + materialPath);
            if (!asset || !material || !material.mainTexture)
                throw new InvalidOperationException("Missing model or textured material: " + modelPath);

            var placement = new GameObject(name).transform;
            placement.SetParent(parent, false);
            placement.localScale = Vector3.one * scale;
            placement.localRotation = rotation;
            placement.localPosition = destination - rotation * (sourceAnchor * scale);
            var model = Object.Instantiate(asset, placement, false);
            model.name = asset.name;
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.sharedMaterial = material;
                renderer.renderingLayerMask = lights;
                if (firstPerson)
                {
                    renderer.gameObject.layer = CardboardMarkerHand.HandLayer;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.allowOcclusionWhenDynamic = false;
                }
            }
            return model.transform;
        }
    }
}
