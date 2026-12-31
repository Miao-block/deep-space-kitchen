using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static bool AvailablePack(GameItem pack) =>
        pack!=null && IsSpicePack(pack.identifier) && pack.unitCount>0 && SpiceLeft(pack) is >0 and <=SpiceUses &&
        GeneralHelper.IsItemEffectivelyOwned(pack) && !pack.IsTag(PartTag) &&
        !ItemPinHelper.IsPinned(pack) && pack.parentInventory is { } origin && !origin.IsRemoveLocked() &&
        pack.contentWindow==null && pack.examineWindow==null && pack.MayRemove() && pack.MaxNumRemove()>0;

    internal static bool CanSeasonIngredient(Pan pan,IngredientSlot slot,GameItem pack) =>
        pan.CanSeasonIngredient(slot) && AvailablePack(pack);

    internal static bool TrySeasonIngredient(Pan pan,IngredientSlot slot,GameItem pack,Func<Pan,bool> commit)
    {
        if(!CanSeasonIngredient(pan,slot,pack))return false;
        var def=Seasonings[pack.identifier];
        var next=StagePan(pan);
        return next.TrySeasonIngredient(slot,def.Name,pack.identifier,1m/SpiceUses,def.Tags,def.Tastes,SeasoningCost(pack)) &&
            UseExtraDose(pack,()=>commit(next));
    }

    // A repeated direct dose uses the existing child in that slot. A dose
    // applied to one solid travels inside its existing physical item instead.
    private static bool UseExtraDose(GameItem pack,Func<bool> commit)
    {
        if(!AvailablePack(pack))return false;
        var origin=pack.parentInventory;
        var shape=pack.modifiedShape;
        int count=pack.unitCount, left=SpiceLeft(pack);
        decimal price=SpicePrice(pack);
        bool consume=count==1 && left==1, done=false;
        try
        {
            if(consume)
            {
                if(!origin.Expel(pack) || pack.parentInventory!=null)return false;
            }
            else
            {
                if(left==1)pack.SetUnitCount(count-1);
                MarkSpice(pack,price,left==1?SpiceUses:left-1);
            }
            if(!commit())return false;
            done=true;
        }
        finally
        {
            if(!done)
            {
                if(consume && pack.parentInventory==null)
                {
                    pack.modifiedShape=shape;
                    if(!origin.UncheckedAccept(pack))throw new InvalidOperationException("未能退回未使用的调料");
                }
                else if(!consume)
                {
                    if(pack.unitCount!=count)pack.SetUnitCount(count);
                    MarkSpice(pack,price,left);
                }
            }
        }
        if(consume)pack.Destroy();
        return true;
    }

    private static bool WithRetiredSpices(WokBinding binding,Pan staged,Func<bool> commit)
    {
        if(binding.Pan.Seasonings.Count==staged.Seasonings.Count)return commit();
        var retired=new List<GameItem>();
        var storage=binding.Storage;
        bool done=false;
        try
        {
            foreach(var entry in binding.Pan.Seasonings)
            {
                if(staged.Seasonings.Any(p=>p.Slot==entry.Slot))continue;
                var child=storage.childItems.SingleOrDefault(x=>x.ReadTagInt(PartTag)==-entry.Slot);
                if(child==null || !MeasuredItem(entry,child))return false;
                bool locked=storage.overrideLockRemove;
                storage.overrideLockRemove=false;
                try
                {
                    if(!storage.Expel(child))return false;
                }
                finally
                {
                    storage.overrideLockRemove=locked;
                    if(child.parentInventory==null)retired.Add(child);
                }
            }
            done=commit();
        }
        finally
        {
            if(!done)RestoreNativeParts(binding,retired);
        }
        if(done)foreach(var child in retired)child.Destroy();
        return done;
    }

    private static bool MeasuredItem(SeasoningPortion entry,GameItem child) =>
        entry.Distribution!=null && IsSpicePack(child.identifier) && Seasonings[child.identifier].Name==entry.Name;

#if COOKING_WALL || COOKING_DINER
    static partial void AppendSeasoningGuidance(TooltipLines text,Pan pan,bool detailed)
    {
        if(pan.Seasonings.Any(s=>s.Distribution!=null))
        {
            string amount=string.Join("、",pan.Seasonings.Where(s=>s.Distribution!=null)
                .Select(s=>s.Name+" ×"+(s.Doses<.01m?"<0.01":s.Doses.ToString("0.##"))));
            text.AddLine(amount+(pan.LiquidMicroliters==0 && pan.Seasonings.Any(s=>s.Distribution?[0]>0)
                ?" · 还有未拌开的调料，翻拌后随菜带走":""));
        }
        if(pan.Tastes.ContainsKey("葱香"))
            text.AddLine(pan.Tastes.ContainsKey("苦味")?"葱油过焦 · 苦味已入油":"管葱煸香 · 舀油可带走葱香");
        if(pan.Tastes.ContainsKey("焙椒香"))text.AddLine("辣谷粉油煸 · 焙椒香");
        if(pan.Tastes.ContainsKey("炝椒香"))text.AddLine("热油炝椒 · 椒香已入油");
        if(pan.Tastes.ContainsKey("泼辣香"))text.AddLine("热油泼辣 · 辣香已入油");
        if(detailed && pan.WaterMicroliters>0 && (pan.IngredientCount==0 || pan.SauceThickness>0))
            text.AddLine("炒勺试拌 · "+pan.SpoonCoating);
        if(detailed && CookingScore.SaltNotice(pan) is {Length:>0} salt)
            text.AddLine(salt,color:CookingScore.TooSalty(pan)?RenderHandler.ColorPalette.LightRed:RenderHandler.ColorPalette.LightGreen);
        if(detailed && Pairings.SoupNotice(pan) is {Length:>0} soup)
            text.AddLine(soup,color:Pairings.HasSoupVolume(pan)?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed);
    }
#endif
}
