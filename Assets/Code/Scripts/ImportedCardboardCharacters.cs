using UnityEngine;

namespace Cardboard
{
    public static class ImportedCardboardCharacters
    {
        static readonly string[] Names =
        {
            "HumanLera", "HumanKolya", "HumanNastya",
            "human1", "human2", "human3", "human4", "workingperson"
        };

        public static int VariantCount => Names.Length;

        public static string NameForVariant(int variant)
        {
            int index = variant % VariantCount;
            return Names[index < 0 ? index + VariantCount : index];
        }

        public static Transform Create(Transform parent, int variant)
        {
            string model = NameForVariant(variant);
            var prefab = Resources.Load<GameObject>("CardboardCharacters/" + model);
            if (!prefab) throw new System.InvalidOperationException("Missing imported character prefab: " + model + ". Run Cardboard/Use imported people in the editor.");
            return Object.Instantiate(prefab, parent, false).transform;
        }
    }
}
