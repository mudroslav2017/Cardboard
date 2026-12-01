using UnityEngine;

namespace Cardboard
{
    [DisallowMultipleComponent]
    public sealed class FactorySewerModule : MonoBehaviour
    {
        public enum DenSide { None, Left, Right }

        [HideInInspector] public string moduleId;
        [HideInInspector] public int hatchA = -1;
        [HideInInspector] public int hatchB = -1;
        public DenSide ratDen;
    }
}
