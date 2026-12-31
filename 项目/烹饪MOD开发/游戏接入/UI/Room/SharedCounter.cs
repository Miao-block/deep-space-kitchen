#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static void ReleaseCounter()
    {
        if (pass?.Window.rectTransform != null && pass.Window.IsVisible()) pass.Window.Hide();
    }

    // The shop's central 18 x 4 sale inventory ends before the telephone and
    // cassette deck. The marked patch has no native cells. Use one independent
    // grid in both views and never transfer its items into a sale inventory.
    private static Vector3 CounterEdge()
    {
        // Fixed counter coordinates in both the still frame and the turn animation.
        var view=canvas!;
        var center=view.rect.center;
        float half=pass!.Grid.heightPixels*.5f;
        return view.TransformPoint(center.x+792*scale,
            center.y+Mathf.Max(-76*scale,-116*scale+half),0);
    }

    private static void ShareCounter()
    {
        if (InKitchen) ShowGrid(pass!,RoomGeometry.Zones(false)["shared"]);
        else
        {
            var bay=pass!;
            bay.Window.Show();
            var grid=bay.Grid;
            var t=bay.Window.rectTransform;
            // Real cabinet windows, customer panels and the cassette slot keep priority.
            t.SetAsFirstSibling();
            t.position+=CounterEdge()-grid.rectTransform.TransformPoint(grid.widthPixels,-grid.heightPixels*.5f,0);
        }
    }
}
#endif
