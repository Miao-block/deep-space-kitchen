using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static class CookingArt
{
    internal static Sprite? Sprite(string key)
    {
        var ui = CustomUIManager.Instance;
        return ui == null ? null : ui.GetModSprite(ModEntry.Id, "cooking_wall_" + key, true);
    }
}
