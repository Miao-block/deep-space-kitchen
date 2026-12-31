#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Movable windows keep their native position and player-controlled stacking.
    // When the room is rebuilt, lift any open containers above the new wall once.
    private static void RevealOpenContainers()
    {
        if (WindowsHandler.current == null || root == null) return;
        var host = root.parent;
        var windows = WindowsHandler.current.visibleWindows
            .Where(w => w != null && w.rectTransform != null && w.IsVisible() &&
                w.canMove && w.parentItems is { Count: > 0 } && w.rectTransform.parent == host &&
                w.rectTransform.GetSiblingIndex() < root.GetSiblingIndex())
            .OrderBy(w => w.rectTransform.GetSiblingIndex()).ToArray();
        foreach (var w in windows) w.rectTransform.SetAsLastSibling();
    }

    // Keep track of open tools for click-through protection only.
    private static readonly HashSet<PixelWindow> openTools = new();

    internal static void PanOpened(PixelWindow window)
    {
        if (!InKitchen) return;
        openTools.Add(window);
        for (int i = 0; i < 2; i++)
            if (ReferenceEquals(Wok(i)?.contentWindow, window)) inspected[i] = Wok(i);
    }

    internal static void PanClosed(PixelWindow window)
    {
        openTools.Remove(window);
    }

    private static Rect Bounds(PixelWindow w)
    {
        // PixelWindow uses an empty transform at the upper left. Like the
        // native FixBounds, measure the frame, not that transform's rect.
        var t=w.rectTransform;
        var start=root!.InverseTransformPoint(t.position);
        var end=root.InverseTransformPoint(t.TransformPoint(w.widthPixels,-w.heightPixels,0));
        return new Rect(start.x+960,540-start.y,end.x-start.x,start.y-end.y);
    }
}
#endif
