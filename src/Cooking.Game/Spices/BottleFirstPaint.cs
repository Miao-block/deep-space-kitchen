#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// PlayerStore.DecodeSaveItem invokes onLoaded before moving each item out of
// its temporary inventory. PixelWindow.Show clears highlights, but does not
// rebind sprites. Keep the latest requested icon on the item's own render root.
internal sealed class BottleFirstPaint : MonoBehaviour
{
    private GameItemElement? item;
    private string bottleId = "";
    private string icon = "";
    private bool applied;

    internal static void Bind(GameItemElement view, string key, bool force = false)
    {
        if (view.IsDestroyed() || view.handler == null) return;
        var root = view.handler.gameObject;
        var paint = root.GetComponent<BottleFirstPaint>() ?? root.AddComponent<BottleFirstPaint>();
        if (!force && paint.applied && ReferenceEquals(paint.item, view)
            && paint.bottleId == view.identifier && paint.icon == key
            && view.useSpriteFromMod && view.spriteAtlasPath == ModEntry.Id && view.spritePath == key)
            return;
        paint.item = view;
        paint.bottleId = view.identifier;
        paint.icon = key;
        paint.applied = false;
        paint.Apply();
    }

    // The first OnEnable can precede Bind. Reparenting covers already-open
    // inventories; enabling covers shelves, backpacks and tabbed storage.
    private void OnEnable()
    {
        applied = false;
        Apply();
    }

    private void OnTransformParentChanged()
    {
        applied = false;
        if (isActiveAndEnabled) Apply();
    }

    private void Apply()
    {
        var view = item;
        if (view == null || view.IsDestroyed() || view.identifier != bottleId ||
            view.handler == null || view.handler.gameObject != gameObject ||
            view.background == null || view.fakeBackground == null ||
            view.background.image == null || view.fakeBackground.image == null) return;
        if (!view.useSpriteFromMod || view.spriteAtlasPath != ModEntry.Id || view.spritePath != icon)
        {
            view.SetSprite(ModEntry.Id,icon);
            view.useSpriteFromMod = true;
        }
        // A donor bottle may still have the base game's fill/highlight overlay.
        // Only clear orphan layers, never disable a live modifier.
        if (view.getItemSpriteModifierForItemFunc == null) view.HandleInnateModSprite();
        view.ValidatePartialSprite();
        applied = true;
    }

    private void OnDestroy()
    {
        applied = false;
        item = null;
    }
}
#endif
