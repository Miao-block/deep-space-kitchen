namespace ProbablyStolenCooking.Core;

public sealed partial class DoughBatch
{
    // Ingredient volumes remain the single source of mass. A mark only
    // records which pigment a named ingredient owns and where it landed.
    public record struct PowderMark(string Name,int Color,float X,float Y);
    public List<PowderMark> Powder { get;set; }=new();
    public static int PowderColor(string id)=>id switch
    {
        "cooking_dough_rice_flour" or "大米粉"=>0xeff4ff,
        "cooking_dough_corn_flour" or "玉米粉"=>0xffdc7e,
        "cooking_dough_corn_starch" or "cooking_dough_starch" or "玉米淀粉" or "淀粉"=>0xffea9b,
        "cooking_dough_metal_dust" or "金属粉尘" or "metal_ingot" or "scrap_metal"
            or "compacted_scrap_metal" or "nuts_metal" or "nails_metal" or "wire"=>0x959faa,
        "cooking_dough_wheat_flour" or "cooking_synthetic_flour" or "小麦粉" or "合成面粉" or "cooking_dough_gluten"=>0xffebc7,
        _=>0
    };
    void AddLayer(PowderMark layer)
    {
        // Repeated portions at the same point need no duplicate marks.
        if(Powder.Contains(layer))return;
        if(Powder.Count>=64)Powder.RemoveAt(0);
        Powder.Add(layer);
    }
    bool DepositPowder(DrinkInput input,string role,long n,float x,float y)
    {
        int c=PowderColor(input.Id);
        if(c==0 || role=="filling")return false;
        x=Math.Clamp(x,.08f,.92f);y=Math.Clamp(y,.08f,.92f);
        AddLayer(new(string.IsNullOrEmpty(input.Name)?input.Id:input.Name,c,x,y));
        float radius=.1f+.165f*Math.Min(1,MathF.Sqrt(n/100000f));
        for(int i=0;i<Cells;i++)
        {
            float dx=(i%Side+.5f)/Side-x,dy=(i/Side+.5f)/Side-y;
            float mound=Math.Max(0,1-(dx*dx+dy*dy)/(radius*radius));
            Depth[i]=Math.Min(1.4f,Depth[i]+mound);
        }
        ResetSpring();
        return true;
    }
}
