#if COOKING_WALL
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Only these two foods have this target. A score is never stored on the
    // egg. The physical ingredient and its measured sugar use RecoveredTag.
    private const string EggFoamTag=ModEntry.Id+".egg_foam";
    private const string WhiteSugarId="cooking_white_sugar";

    // Only a still-beatable, already whipped egg has a permit. Reuse the
    // existing record string, not a Pan or a second JSON copy on every hover.
    private static readonly ConditionalWeakTable<GameItem,string> beatableEggs=new();

    private static string EggHint(int stage)=>stage switch
    {
        1=>"起泡 · 可撒白糖，汤勺再打成软尖。",
        2=>"软尖 · 提起会弯，可烤。再打一次立峰。",
        3=>"挺峰 · 可以进烤箱了，再打容易消泡。",
        4=>"细密挺峰 · 现在入炉，再打就消泡。",
        5=>"过打 · 泡沫已塌，还能烤或下锅。",
        _=>"汤勺拖到这份蛋上打发，可分次撒白糖。"
    };

    private static void RefreshRecoveredEgg(GameItem item,IngredientPortion part)
    {
        if(item.identifier is "cooking_vat_egg" or "cooking_earth_egg")
            DescribeFoam(item,part);
    }

    private static void DescribeFoam(GameItem item,IngredientPortion? part)
    {
        int stage=item.ReadTagInt(EggFoamTag);
        beatableEggs.Remove(item);
        bool active=part!=null && stage>0 && WhippedEgg.Stage(part)==stage && WhippedEgg.CanBeat(part);
        if(active)beatableEggs.Add(item,item.ReadTagString(RecoveredTag));
        decimal added=part==null?0:WhippedEgg.SugarDoses(part);
        bool spaced=part!=null && WhippedEgg.SpacedSugar(part);
        var hint=stage==3 && spaced ? "挺峰 · 已经站稳，还能再打一次。" : EggHint(stage);
        if(!active && stage!=5)
        {
            var peak=WhippedEgg.PeakName(stage);
            hint=part!=null && WhippedEgg.HasSet(part)
                ? (peak==""?"":peak+" · ")+"已受热，不能再打发。可下锅或烘烤。"
                : "这份蛋已处理，不能再打发。";
        }
        if(added>0)hint+="\n"+(spaced?"分次加糖":"白糖")+$" ×{added:0.##}";
        string old=item.shortDescription??"";
        int fresh=old.IndexOf(FreshLine,StringComparison.Ordinal);
        item.shortDescription=fresh<0?hint:hint+old.Substring(fresh);
    }

    // Keep the original receiver while chopping, seasoning a board slot or
    // ladling a pan. Hover only inspects the slot and the jar's first pack.
    private static bool EggTool(GameItem tool,GameItem egg)=>!egg.IsTag(PartTag) &&
        WallPreview.AtPlayerGrid(egg) &&
        (tool.identifier==LadleId || (egg.IsTag(EggFoamTag) &&
          (tool.identifier==WhiteSugarId || (spiceJars.TryGetValue(tool,out var jar) &&
             JarDose(jar,out var pack) && pack?.identifier==WhiteSugarId))));

    private static bool EggReady(GameItem egg)=>egg.identifier is "cooking_vat_egg" or "cooking_earth_egg" &&
        egg.unitCount==1 && !egg.IsTag(PartTag) && !IsSoldMeal(egg) && !egg.IsTag(ExpiredTag) &&
        egg.contentWindow==null && egg.examineWindow==null && ReadCut(egg)==CutLevel.Whole &&
        (egg.IsTag(RecoveredTag)
            ? egg.ReadTagInt(EggFoamTag) is >=1 and <5 && beatableEggs.TryGetValue(egg,out var record) &&
                record==egg.ReadTagString(RecoveredTag)
            : !egg.IsTag(EggFoamTag)) &&
        WallPreview.AtPlayerGrid(egg) && KitchenDropTargets.CanTake(egg);

    private static bool CanWhipEgg(GameItem tool,GameItem egg,out GameItem? sugar)
    {
        sugar=null;
        if(tool.unitCount!=1 || tool.IsTag(PartTag) || IsSoldMeal(tool) ||
            !KitchenDropTargets.CanTake(tool) || !EggReady(egg))return false;
        if(tool.identifier==LadleId)return true;
        if(!egg.IsTag(EggFoamTag))return false;
        if(tool.identifier==WhiteSugarId)sugar=tool;
        else if(!spiceJars.TryGetValue(tool,out var jar) || !JarDose(jar,out sugar))return false;
        return sugar?.identifier==WhiteSugarId && AvailablePack(sugar);
    }

    private static void WhipEgg(GameItem tool,GameItem egg)
    {
        if(!CanWhipEgg(tool,egg,out var sugar) || !FreshForKitchen(egg))return;
        var original=egg.parentInventory;
        var old=egg.ReadTagString(RecoveredTag);
        int before=egg.ReadTagInt(EggFoamTag);
        var staged=new Pan(PanKind.Wok);
        IngredientPortion? updated=null;
        if(TryLoadFood(staged,egg) is not { } food || WhippedEgg.Stage(food)!=before ||
            !staged.EnableBoardTransfer(food.Slot))return;
        bool Commit(Pan next)
        {
            var piece=next.Ingredients[0];
            if(!WhippedEgg.Apply(piece,sugar!=null) || !EggReady(egg) ||
                !ReferenceEquals(original,egg.parentInventory) || old!=egg.ReadTagString(RecoveredTag) ||
                before!=egg.ReadTagInt(EggFoamTag))return false;
            var blob=JsonConvert.SerializeObject(next.CaptureState());
            int stage=WhippedEgg.Stage(piece);
            try
            {
                egg.ModifyTag(RecoveredTag,t=>t.Enable().SetString(blob),false);
                egg.ModifyTag(EggFoamTag,t=>t.Enable().SetInt(stage),false);
            }
            catch
            {
                if(before==0)
                {
                    egg.ModifyTag(RecoveredTag,t=>t.Disable(),false);
                    egg.ModifyTag(EggFoamTag,t=>t.Disable(),false);
                }
                else
                {
                    egg.ModifyTag(RecoveredTag,t=>t.Enable().SetString(old),false);
                    egg.ModifyTag(EggFoamTag,t=>t.Enable().SetInt(before),false);
                }
                throw;
            }
            updated=piece;
            return true;
        }
        bool changed=sugar==null?Commit(staged):TrySeasonIngredient(staged,food.Slot,sugar,Commit);
        if(!changed)return;
        DescribeFoam(egg,updated);
        RefreshEggSkin(egg);
    }

    // The two vessels are appearance only. Retain the egg, its grid shape and
    // all original target handlers. An upright peak doubles after staged sugar.
    private static readonly (int x,int y)[][] EggFoamDots={
        Array.Empty<(int,int)>(),
        new[]{(2,3),(6,3),(9,3)},
        new[]{(3,3),(7,3),(4,2),(7,2),(10,3)},
        new[]{(3,4),(8,4),(6,3),(6,0)},
        new[]{(1,3),(5,3),(9,3),(9,0),(2,0)},
        new[]{(4,4),(7,4)}
    };

    private static string FoamBase(bool vat)=>vat?"cooking_jar_13_milk_5":"cooking_bowl_soup_clear_shallow";

    private static Sprite? FoamSprite(CustomUIManager ui,string key,int width,int height)
    {
        var sprite=ui.GetModSprite(ModEntry.Id,key,true);
        return sprite!=null && sprite.rect.width==width && sprite.rect.height==height?sprite:null;
    }

    private static bool FoamLayers(CustomUIManager ui,bool vat,int stage,out Sprite? top,out Sprite? white,out Sprite? yolk)
    {
        top=FoamSprite(ui,stage is 3 or 4?"cooking_cold_dough":"cooking_cold_round",5,5);
        white=vat?FoamSprite(ui,"cooking_cold_cluster_dough",9,9):null;
        yolk=vat && stage is 3 or 4?FoamSprite(ui,"cooking_cold_round",5,5):top;
        return top!=null && (!vat || white!=null && yolk!=null);
    }

    private static void RefreshEggSkin(GameItem item)
    {
        bool vat=item.identifier=="cooking_vat_egg";
        string raw=vat?"cooking_vat_egg_large":"cooking_earth_egg", prepared=FoamBase(vat);
        if(!item.useSpriteFromMod || item.spriteAtlasPath!=ModEntry.Id ||
            (item.spritePath!=raw && item.spritePath!=prepared))return;
        int stage=item.ReadTagInt(EggFoamTag);
        if(stage==0 && item.spritePath==raw)return;
        int w=vat?1:2,h=vat?2:1;
        var ui=CustomUIManager.Instance;
        bool draw=stage>0 && stage<EggFoamDots.Length && item.shape?.width==w && item.shape.height==h &&
            ui!=null && FoamSprite(ui,prepared,w*16,h*16)!=null && FoamLayers(ui,vat,stage,out _,out _,out _);
        string key=draw?prepared:raw;
        if(item.spritePath!=key)item.SetSprite(ModEntry.Id,key);
        if(ui!=null && item is GameItemElement view && !view.IsDestroyed() &&
            view.background?.image!=null && view.fakeBackground?.image!=null)
        {
            view.ValidatePartialSprite();
            view.HandleInnateModSprite();
        }
    }

    private static void BindEgg(GameItem egg)
    {
        var may=egg.mayItemTargetThisFunc;
        var can=egg.canItemTargetThisFunc;
        var act=egg.onItemTargetThisFunc;
        egg.mayItemTargetThisFunc=(src,dst)=>EggTool(src,dst)?CanWhipEgg(src,dst,out _):
            may?.InvokeAllReduce(src,dst,InvokeFuncExtensions.BoolReduceOR) ??
            (src.mayThisTargetItemFunc!=null || src.mayItemTargetItemFunc!=null);
        egg.canItemTargetThisFunc=(src,dst)=>EggTool(src,dst)?CanWhipEgg(src,dst,out _):
            can?.InvokeAllReduce(src,dst,InvokeFuncExtensions.BoolReduceOR) ??
            (src.canThisTargetItemFunc!=null || src.canItemTargetItemFunc!=null);
        egg.onItemTargetThisFunc=(src,dst)=>
        {
            if(EggTool(src,dst))WhipEgg(src,dst);
            else act?.Invoke(src,dst);
        };
        string plain=egg.shortDescription;
        void Refresh(GameItem item)
        {
            if(item.IsTag(EggFoamTag) || item.IsTag(RecoveredTag))
                DescribeFoam(item,TryLoadFood(new Pan(PanKind.Wok),item));
            else if(item.shortDescription==plain)item.shortDescription=plain+"。"+EggHint(0);
            RefreshEggSkin(item);
        }
        Refresh(egg);
        egg.onLoaded+=Refresh;
        var previous=egg.getItemSpriteModifierForItemFunc;
        egg.getItemSpriteModifierForItemFunc=item=>
        {
            var original=previous?.Invoke(item);
            int stage=item.ReadTagInt(EggFoamTag);
            bool vat=item.identifier=="cooking_vat_egg";
            if(stage<1 || stage>=EggFoamDots.Length || item.spritePath!=FoamBase(vat) ||
                CustomUIManager.Instance is not { } ui || ui==null ||
                !FoamLayers(ui,vat,stage,out var foam,out var white,out var yolk))return original;
            var parts=new List<ItemSpriteModifier>((original?.Count??0)+EggFoamDots[stage].Length+(vat?2:0));
            if(original!=null)parts.AddRange(original);
            if(vat)
            {
                parts.Add(new ItemSpriteModifier(white!,new Vector2(3,-16),0,false,parts.Count,false,Color.white));
                parts.Add(new ItemSpriteModifier(yolk!,new Vector2(5,-17),0,false,parts.Count,false,new Color32(255,213,91,255)));
            }
            int left=vat?0:8;
            foreach(var (x,y) in EggFoamDots[stage])
            {
                Color32 tint=stage==5?new(244,208,143,255):y>=3?new(254,220,176,255):new(255,255,253,255);
                parts.Add(new ItemSpriteModifier(foam!,new Vector2(left+x,-y),0,false,parts.Count,false,tint));
            }
            return parts;
        };
    }
}
#endif
