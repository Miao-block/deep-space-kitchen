using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string BladeTag=ModEntry.Id+".blade.v1";
    private const string CookedCutTag=ModEntry.Id+".cooked_cut.v1";
    internal const string Crack="拍裂", Strip="撕鸡丝", Patties="压4饼";

    internal static string BladeName(GameItem? food)
    {
        if(food==null || !food.IsTag(BladeTag))return "";
        return food.ReadTagString(BladeTag) switch
        {
            Crack when food.identifier=="cooking_cucumber" && ReadCut(food)==CutLevel.Quartered=>Crack,
            Strip when food.identifier=="cooking_earth_chicken" && ReadCut(food)==CutLevel.FinelyChopped=>Strip,
            _=>""
        };
    }

    internal const string Slice="切出1/4";
    internal static bool DirectAction(string key)=>key==Patties || key==Slice;
    internal static bool LastSlice(GameItem food)=>
#if COOKING_WALL
        food.identifier==PlatedFoodId && (IsPuddingSlice(food) || BoardQuarter(food));
#else
        false;
#endif
    private static bool BoardStock(GameItem item)=>
#if COOKING_WALL
        PattyStock(item) || (item.identifier==PlatedFoodId && PlateCuttable(item)) ||
#endif
        CanBoardIngredient(item);
    private static bool BoardPortion(GameItem item)=>
#if COOKING_WALL
        BoardPatty(item) || LastSlice(item) ||
#endif
        CanBoardIngredient(item);

    internal static string SpecialCut(GameItem? food)
    {
        if(food==null || food.unitCount!=1)return "";
#if COOKING_WALL
        if(PattyStock(food))return Patties;
        if(food.identifier==PlatedFoodId && PlateCuttable(food))return Slice;
#endif
        if(food.identifier=="cooking_cucumber" && ReadCut(food)==CutLevel.Whole)return Crack;
        if(food.identifier=="cooking_earth_chicken" && food.IsTag(CookedCutTag) &&
            food.IsTag(RecoveredTag) && ReadCut(food)<CutLevel.FinelyChopped)return Strip;
        return "";
    }

    // A recovered piece is authoritative. Only use this bit for appearance and
    // picking a gesture; recooking still reads the full recovered layer.
    private static void BoardHeat(GameItem item,IngredientPortion piece)
    {
#if COOKING_WALL
        RefreshRecoveredEgg(item,piece);
        if(item.identifier==PulpId && item.IsTag(CubeTag) && piece.PreviousPreparation.Count==1 &&
            piece.PreviousPreparation[0].Dough is { } dough)
        {
            item.ModifyTag(CubeTag,t=>t.Enable().SetInt(CubeStage(dough,piece.Thermal.Charring)),false);
            RefreshPulpSprite(item);
            return;
        }
#endif
        if(item.identifier is not ("cooking_earth_chicken" or "cooking_earth_steak"))return;
        if(piece.Thermal.Maturity>=100)
            item.ModifyTag(CookedCutTag,t=>t.Enable(),false);
        UpdateCutArtwork(item);
    }

    private static void BindCutLook(GameItem item)
    {
        if(item.identifier is "cooking_earth_chicken" or "cooking_earth_steak" or
           "cooking_cucumber" or "cooking_tube_onion" or "cooking_red_tomato")
            item.onLoaded+=loaded=>
            {
                if(loaded.identifier is "cooking_earth_chicken" or "cooking_earth_steak" &&
                    loaded.IsTag(RecoveredTag) && !loaded.IsTag(CookedCutTag))
                {
                    var state=new Pan(PanKind.Wok);
                    if(ReturnIngredient(state,loaded)>0)
                    {
                        BoardHeat(loaded,state.Ingredients.Single());
                        return;
                    }
                }
                UpdateCutArtwork(loaded);
            };
    }

    private static void UpdateCutArtwork(GameItem item)
    {
#if COOKING_WALL
        if(item.identifier is not ("cooking_earth_chicken" or "cooking_earth_steak" or
           "cooking_cucumber" or "cooking_tube_onion" or "cooking_red_tomato"))return;
        int cut=(int)ReadCut(item);
        if(cut==0)return;
        string key=item.identifier;
        if(key=="cooking_tube_onion" && item.spritePath?.StartsWith(key+"_large",StringComparison.Ordinal)==true)
            key+="_large";
        if(item.IsTag(CookedCutTag))key=key switch
        {
            "cooking_earth_steak"=>"cooking_steak_cooked",
            "cooking_earth_chicken"=>"cooking_chicken_cooked",
            _=>key
        };
        key=BladeName(item) switch
        {
            Crack=>"cooking_cucumber_crack",
            Strip=>"cooking_chicken_strips",
            _=>key+(cut==6?"_fine":cut==5?"_mince":"_cut")
        };
        if(ModLoader.Mods?.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites.TryGetValue(key,out var sprite)==true &&
           sprite!=null)BottleSprite(item,key);
#endif
    }

    internal sealed partial class BoardLine
    {
        internal string UseBlade(GameItem expected,string action)
        {
            if(!ReferenceEquals(Center.childItem,expected) || action=="" || SpecialCut(expected)!=action ||
                CheckCut()!=CutStatus.Ready)return "请检查案板和食材";
#if COOKING_WALL
            if(action==Patties)return PressPatties(expected);
            if(action==Slice)return CutPudding(expected);
#endif
            int next=action==Crack?(int)CutLevel.Quartered:(int)CutLevel.FinelyChopped;
            expected.ModifyTag(CutTag,t=>t.Enable().SetInt(next),false);
            expected.ModifyTag(BladeTag,t=>t.Enable().SetString(action),false);
            UpdateCutArtwork(expected);
            CookingAudio.PlayChop();
            changed=true;
            Advance();
            return action==Crack?"已拍裂，可接着横切":"已撕鸡丝";
        }
    }
}
