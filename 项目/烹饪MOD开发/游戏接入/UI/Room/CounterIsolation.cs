#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // RenderHandler.RaycastElement scans RaycastAll for a TreeNodeRender, skipping
    // ordinary Images. A full-screen kitchen backdrop alone cannot block it.
    // Keep the actual windows alive for AtShop, drag ownership and the turn animation.
    private static readonly Dictionary<Transform,CanvasGroup> counterMasks = new();
    private static readonly HashSet<Transform> currentFixtures = new();
    private static readonly List<Transform> expiredFixtures = new();

    private static void ReleaseIsolation()
    {
        foreach (var pair in counterMasks)
        {
            CanvasGroup? mask = pair.Value;
            RestoreMask(ref mask);
        }
        counterMasks.Clear();
        currentFixtures.Clear();
        expiredFixtures.Clear();
    }

    private static void IsolateCounter()
    {
        if (!InKitchen || root == null) return;
        var e = EmporiumEntry.Instance;
        currentFixtures.Clear();
        void FixtureRoot(Transform? t)
        {
            if (t == null || root!.IsChildOf(t) || inventory!.IsChildOf(t) ||
                pass?.Window.rectTransform?.IsChildOf(t) == true) return;
            currentFixtures.Add(t);
        }

        FixtureRoot(e.storeInteractables == null ? null : e.storeInteractables.transform);
        // StorePC is a TooltipInterface on a separate world canvas, not a PixelWindow.
        var shop = StoreUIManager.Instance;
        if (shop != null)
        {
            if (shop.worldInteractCanvas != null) FixtureRoot(shop.worldInteractCanvas.transform);
            if (shop.pcScreenObject != null) FixtureRoot(shop.pcScreenObject.transform);
        }
        var pc = PCUIManager.Instance;
        if (pc != null)
        {
            if (pc.storePC != null) FixtureRoot(pc.storePC.transform);
            if (pc.panel != null) FixtureRoot(pc.panel.transform);
        }
        var shutter = StoreShutterButton.Instance;
        if (shutter != null && shutter.blockerGameObject != null &&
            shutter.blockerGameObject.transform.parent is RectTransform holder && holder.parent == windowRoot)
            FixtureRoot(holder);
        FixtureRoot(e.backInvWindow?.rectTransform);
        FixtureRoot(e.frontInvWindow?.rectTransform);
        FixtureRoot(e.trashInvWindow?.rectTransform);
        FixtureRoot(e.docInvWindow?.rectTransform);
        FixtureRoot(e.showcaseWindow?.rectTransform);
        FixtureRoot(e.cassettePlayerWindow?.rectTransform);
        FixtureRoot(e.faucetWindow?.rectTransform);
        FixtureRoot(e.drainInvWindow?.rectTransform);
        FixtureRoot(e.vendingMachineWindow?.rectTransform);
        FixtureRoot(e.vendingFountainWindow?.rectTransform);
        FixtureRoot(e.hiddenWindow?.rectTransform);
        FixtureRoot(e.bazarLeftInvWindow?.rectTransform);
        FixtureRoot(e.stashHolderWindow?.rectTransform);

        // Some devices already have a separate window open when the player turns.
        // Leave unrelated movable containers and the shared handoff grid alone.
        if (WindowsHandler.current != null)
            foreach (var w in WindowsHandler.current.visibleWindows)
                if (w.parentItems is { Count: > 0 } items &&
                    ((e.dossier != null && items.Contains(e.dossier)) ||
                     (e.cassettePlayer != null && items.Contains(e.cassettePlayer))))
                    FixtureRoot(w.rectTransform);

        foreach (var pair in counterMasks)
            if (!currentFixtures.Contains(pair.Key)) expiredFixtures.Add(pair.Key);
        foreach (var t in expiredFixtures)
        {
            CanvasGroup? mask = counterMasks[t];
            RestoreMask(ref mask);
            counterMasks.Remove(t);
        }
        expiredFixtures.Clear();

        foreach (var t in currentFixtures)
        {
            if (!counterMasks.TryGetValue(t, out var mask) || mask == null)
            {
                mask = t.gameObject.AddComponent<CanvasGroup>();
                if (mask == null) continue;
                counterMasks[t] = mask;
                mask.blocksRaycasts = false;
                mask.interactable = false;
            }
            // Show projected counter art while turning, with input still locked.
            mask.alpha = movingParts.Count == 0 ? 0 : 1;
        }
    }
}
#endif
