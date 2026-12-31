#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

// ModLoader imports each Textures/Items PNG as one sprite and owns its
// texture. The full-screen RawImage borrows it without a per-visit copy.
internal static class MarketScenery
{
    internal static Texture2D DrawExit() => Load("cooking_market_exit");

    internal static Texture2D Draw(MarketPlace area)
    {
        return Load(area switch
        {
            MarketPlace.Lower => "cooking_market_lower",
            MarketPlace.Guild => "cooking_market_guild",
            MarketPlace.Upper => "cooking_market_upper",
            MarketPlace.Back => "cooking_market_back",
            _ => throw new ArgumentOutOfRangeException(nameof(area))
        });
    }

    private static Texture2D Load(string key)
    {
        var sprites = ModLoader.Mods?.Find(m => m.Manifest?.ID == ModEntry.Id)?.Sprites;
        if (sprites != null && sprites.TryGetValue(key, out var sprite) &&
            sprite != null && sprite.texture != null)
            return sprite.texture;

        // A partially installed art pack must not strand an open basket.
        Debug.LogError("[CookingMarket] missing background texture: " + key);
        return Texture2D.blackTexture;
    }
}
#endif
