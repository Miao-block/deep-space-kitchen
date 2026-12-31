#if COOKING_WALL
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // The record changes whenever the material changes. Probes never cache
    // ownership, a destination or permission to use the knife.
    private sealed class BoardLot
    {
        internal string Saved="";
        internal bool CanPress;
    }
    private static readonly ConditionalWeakTable<GameItem,BoardLot> boardLots=new();

    private static bool CanPress(DrinkInput? food)=>food is { CanFillSheet:true, Amount:>=1m } &&
        food.IsMincerOutput() && !food.History.Contains("压饼") &&
        (food.Tags.GetValueOrDefault("肉")>0 || food.Tags.GetValueOrDefault("鱼肉")>0 ||
         food.Tags.GetValueOrDefault("动物肉")>0) &&
        food.Material.SourceAmounts.Values.Sum()>0;

    private static bool PattyStock(GameItem item)
    {
        if(item.identifier!=PulpId || item.IsTag(RecoveredTag) || !item.IsTag(PulpTag) ||
            item.unitCount!=1 || !FreshForKitchen(item))return false;
        var lot=boardLots.GetValue(item,_=>new BoardLot());
        string saved=item.ReadTagString(PulpTag);
        if(lot.Saved!=saved)
        {
            lot.CanPress=CanPress(ReadDrinkSolid(item));
            lot.Saved=saved;
        }
        return lot.CanPress;
    }

    static partial void LookAtBoardFood(GameItem item,ref string key)
    {
        if(item.identifier==PulpId && item.IsTag(OnionSpoonTag))
        {
            key="cooking_tube_onion_mince";
            return;
        }
        if(item.identifier==PulpId && item.IsTag(CubeTag))
        {
            key=CubeKey(item.ReadTagInt(CubeTag));
            return;
        }
        if(item.identifier!=PulpId || !item.IsTag(PulpTag))return;
        if(ReadDrinkSolid(item) is { Kind:"mince",History:{ } steps } && steps.Contains("压饼"))
            key="cooking_pulp_patty";
    }

    private static bool BoardPatty(GameItem item)=>item.identifier==PulpId && item.IsTag(PulpTag) &&
        ReadDrinkSolid(item) is { Kind:"mince",History:{ } steps } && steps.Contains("压饼");

    internal sealed partial class BoardLine
    {
        private bool PutProduct(GameItem item,GameSlotInventory slot)
        {
            if(slot.childItem!=null || slot.IsInsertLocked() || slot.IsRemoveLocked() ||
                !ReferenceEquals(slot.GetParentItem(),board))return false;
            destination=slot;
            try{return MoveItem(item,slot) && ReferenceEquals(item.parentInventory,slot);}
            finally{destination=null;}
        }

        private string CutPudding(GameItem original)
        {
            if(Count>=Pan.IngredientCapacity)return "案板上留一个空位";
            var open=Ready.FirstOrDefault(s=>s.childItem==null && !s.IsInsertLocked() && !s.IsRemoveLocked());
            if(open==null)return "右侧需要一个空位";
            busy=true;
            try
            {
                string error=PlateCut(original,s=>PutProduct(s,open));
                if(error!="")return error;
                CookingAudio.PlayChop();
                return $"切下 1/4 · 原盘余 {PuddingQuarters(original)}/4";
            }
            finally{busy=false;changed=true;}
        }

        private string PressPatties(GameItem item)
        {
            if(Count>Pan.IngredientCapacity-3)return "留出三个空位再压饼";
            var slots=Ready.Where(s=>s.childItem==null && !s.IsInsertLocked() && !s.IsRemoveLocked()).Take(4).ToArray();
            if(slots.Length!=4)return "成品区需要四个空位";
            string saved=item.ReadTagString(PulpTag);
            var a=ReadDrinkSolid(item);
            if(a==null || !CanPress(a))return "请换一份肉馅或鱼馅";
            var b=a.SplitPatty();
            var parts=new[]{a.SplitPatty(),b.SplitPatty(),b,a};
            string label=a.Tags.GetValueOrDefault("鱼")>0 || a.Tags.GetValueOrDefault("鱼肉")>0 ? "鱼饼":"肉饼";
            var added=new List<GameItem>();
            long value=item.unitValue,baseValue=item.unitBaseValue;
            if(value<0 || baseValue<0)return "检查馅料价值";
            static long Share(long total,int n)=>total/4+(n<total%4?1:0);
            bool done=false;
            busy=true;
            try
            {
                for(int k=0;k<4;k++)
                {
                    var part=parts[k];
                    part.Name=label;
                    part.History=part.History.Append("压饼").ToArray();
                    var cake=MakeDrinkResidue(part);
                    added.Add(cake);
                    cake.SetValue(Share(value,k));
                    cake.unitBaseValue=Share(baseValue,k);
                    if(item.IsTag(MadeDayTag))cake.ModifyTag(MadeDayTag,t=>t.Enable().SetInt(item.ReadTagInt(MadeDayTag)),false);
                    if(!PutProduct(cake,slots[k]))return "成品区放不下四饼";
                }
                if(!ReferenceEquals(Center.childItem,item) || !Available(item) ||
                    !GeneralHelper.IsItemEffectivelyOwned(board) || !Active || KitchenDropTargets.Pinned(board) ||
                    item.ReadTagString(PulpTag)!=saved || !Center.Expel(item))return "原料已变动";
                done=true;
                item.Destroy();
                return label+" ×4 · 整板可下锅";
            }
            finally
            {
                if(!done)
                {
                    foreach(var cake in added){cake.parentInventory?.Expel(cake);cake.Destroy();}
                    if(item.parentInventory==null && Center.childItem==null)
                    {
                        destination=Center;
                        try{Center.UncheckedAccept(item);}
                        finally{destination=null;}
                    }
                }
                busy=false;
                changed=true;
            }
        }
    }
}
#endif
