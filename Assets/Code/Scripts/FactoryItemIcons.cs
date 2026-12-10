using UnityEngine;

namespace Cardboard
{
    internal static class FactoryItemIcons
    {
        internal static Sprite Load(string name) => name == null ? null : Resources.Load<Sprite>("FactoryItemIcons/" + name);

        internal static Sprite ForItem(CardboardFactoryGame game, Transform item)
        {
            if (item.TryGetComponent(out FactoryKitchenUtensil utensil))
                return Load(utensil.Tool switch
                {
                    FactoryKitchenUtensil.Kind.Knife => "Knife",
                    FactoryKitchenUtensil.Kind.Spatula => "Spatula",
                    FactoryKitchenUtensil.Kind.Ladle => "Ladle",
                    _ => null
                });
            if (item.TryGetComponent(out FactoryKitchenTool tool))
                return Load(game.kitchen && item == game.kitchen.pot ? "Stockpot" : tool.pan ? "Pan" : "Board");
            if (item.TryGetComponent(out FactoryKitchenFood food))
                return Load(food.Rat ? "RatMeat" : food.Sliced ? "SlicedPotato" : "Potato");
            if (item.TryGetComponent(out FactoryTackMine _)) return Load("Mine");
            if (item.TryGetComponent(out FactoryPhysicsProp prop) && prop.instructionSheet ||
                item.TryGetComponent(out FactoryProductionPiece piece) && piece.Stage == ProductionPieceStage.Flattened)
                return Load("Paper");
            return null;
        }
    }
}
