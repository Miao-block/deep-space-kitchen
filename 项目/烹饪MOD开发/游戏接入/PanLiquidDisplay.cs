namespace ProbablyStolenCooking.Integration;

internal static class PanLiquidDisplay
{
    internal static int SurfaceRow(long microliters, double layerMilliliters, int rows)
    {
        if (microliters <= 0)
            return -1;
        // A surface on a boundary is drawn at the top of the lower row.
        double height = microliters / (layerMilliliters * 1000);
        return (int)Math.Min(rows - 1, Math.Ceiling(height) - 1);
    }
}
