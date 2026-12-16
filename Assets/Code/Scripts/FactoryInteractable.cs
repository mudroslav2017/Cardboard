using UnityEngine;

namespace Cardboard
{
    public class FactoryInteractable : MonoBehaviour
    {
        public FactoryAction action;
        public FactoryGear gear;
        public string prompt;

        internal bool UsesCraneAccessKey => action == FactoryAction.Crane &&
            TryGetComponent(out FactoryCraneControl control) && control.access != CraneAccess.Forklift;
    }
}
