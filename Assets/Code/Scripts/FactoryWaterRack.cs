using UnityEngine;

namespace Cardboard
{
    public sealed class FactoryWaterRack : MonoBehaviour
    {
        [SerializeField] GameObject tools;
        [SerializeField] FactoryWaterTool bucket, dryer;

        internal void ResetTools()
        {
            if (bucket.gameObject.activeInHierarchy) bucket.ResetTool();
            if (dryer.gameObject.activeInHierarchy) dryer.ResetTool();
        }

        void Update()
        {
            var game = CardboardFactoryGame.Instance;
            if (game && tools.activeSelf == game.MultiplayerPrototype)
                tools.SetActive(!game.MultiplayerPrototype);
        }
    }
}
