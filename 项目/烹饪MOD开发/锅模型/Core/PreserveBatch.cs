namespace ProbablyStolenCooking.Core;

public sealed class PreserveBatch
{
    public const string Yogurt = "cooking_space_yogurt", MilkPowder = "cooking_milk_powder", Curd = "cooking_yogurt_curd";
    public int Day { get; set; }
    public int MainIdentity { get; set; }
    public int SideIdentity { get; set; }
    public string Product { get; set; } = "";
    public bool Ready(int today) => Day>0 && today>Day;

    public static string ProductFor(string main,string side) => (main,side) switch
    {
        ("cooking_leaf_cabbage","cooking_acid_grass") => "cooking_pickled_leaf",
        ("cooking_cucumber","cooking_vinegar") => "cooking_pickled_cucumber",
        (Yogurt,MilkPowder) => Curd,
        _ => ""
    };
}
