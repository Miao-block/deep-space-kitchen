namespace ProbablyStolenCooking.Core;

public sealed partial class DoughBatch
{
    // Kept by the current station batch. Portions leaving the basin never carry a spare sheet.
    public bool HasSheet {get;set;}
}
