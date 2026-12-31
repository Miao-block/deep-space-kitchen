#if COOKING_WALL || COOKING_DINER
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyStolenCooking.Core;
#if COOKING_DINER
using ProbablyStolenCooking.Dining;
#endif

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
#if COOKING_DINER
    private const bool DinerOrdersEnabled = true;
#else
    private const bool DinerOrdersEnabled = false;
#endif
    private static readonly string[] CutGradeNames = { "原样", "四分", "粗切", "简细切", "细切", "切末", "极细末" };
    private static readonly string[] HeatGradeNames = { "关火", "小火", "中火", "大火" };

    // Internal helper tags that are not customer main-ingredient categories.
    private static readonly HashSet<string> InternalHelperTags = new(StringComparer.Ordinal)
    {
        "可取出", "易碎", "半固体", "黏稠", "下层区", "成分存疑", "加工品", "深加工",
        "罐头", "动物来源", "边角料", "已中和", "来源不明"
    };

    // Add the native hover without editing the item's saved text, tags or value.
    internal static void ServingTooltip(RichTextBuilder text, GameItem item) =>
        BuildCookingTooltip(text, item);

#if COOKING_DINER
    /// <summary>
    /// Returns a concise live order banner for the kitchen wall whenever a diner is waiting
    /// at the front counter, or null when no cooking order is currently active.
    /// </summary>
    internal static (string Header, string Requirement)? CurrentOrderBanner()
    {
        var guest = AtCounter();
        if (guest == null || guest.isBusinessComplete || !Worker(guest)) return null;
        string req = DinerSubtitle(guest);
        if (string.IsNullOrWhiteSpace(req)) return null;
#if COOKING_WALL
        if(TableFor(guest) is {Closed:false} dinner)
            return ("前台点餐　"+guest.displayName,req==dinner.Order?req:req+"\n"+dinner.Order);
        if(visits.TryGetValue(guest,out var visit)&&(visit.Lottery!=null||visit.Story!=null||visit.Plain!=null||IsSupperGuest(guest)||Retiring(guest)||visit.Courses is {Closed:false}))
            return ($"前台点餐　{guest.displayName}",req);
#endif
        return ($"前台点餐：{guest.displayName}（预算 {guest.GetBudget()}₵）", req);
    }
#endif

    internal static void BuildCookingTooltip(RichTextBuilder text, GameItem item)
    {
        if (item == null) return;

#if COOKING_WALL
        if(item.identifier is WallPreview.ChefCert1Id or WallPreview.ChefCert2Id or WallPreview.ChefCert3Id or WallPreview.LicenseId)
        {
            if(PlayerStore.HasInstance && CertificateSupply(PlayerStore.Instance) is {Length:>0} forecast)
                text.AddLine(forecast,color:RenderHandler.ColorPalette.VeryLightCyan);
            return;
        }
        if(SupplierQuote(item) is { } quote) text.AddLine(quote,color:RenderHandler.ColorPalette.VeryLightCyan);
#if COOKING_DINER
        if(DinerOrdersEnabled&&AtCounter() is {isBusinessComplete:false} buyer&&PlainGuest(buyer)&&
            !IsFinishedFood(item)&&!IsDrinkBottle(item)&&PlainCandidate(item))
        {
            string issue=PlainPreview(buyer,item);
            text.AddLine(DinerSubtitle(buyer));
            text.AddLine(issue==""?"✓ 符合前台订单":"× "+issue,
                color:issue==""?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed);
        }
#endif
        // Same path as plated food. This also runs for direct GetTooltipBasic callers.
        // A filled starter or dressing has its own transfer action. Do not
        // advertise the empty bowl's pick-up/filter actions on it.
        if (item.identifier!=BowlId || WaterHelper.GetCurrentCapacityUL(item)==0)
            AppendPortionGuidance(text,item);
        if (AppendDrinkTooltip(text,item)) return;
        if (item.identifier==DoughPieceKey)
        {
            if (ReadDough(item) is { } dough)
                RenderServing(text,0,IntermediateSummary.Describe(dough,ServingDetailsHeld()));
            return;
        }
        if (item.IsTag(PulpTag))
        {
            if (ReadDrinkSolid(item) is { } part)
                RenderServing(text,0,IntermediateSummary.Describe(part,ServingDetailsHeld()));
            return;
        }
        if (item.IsTag(CassetteHelper.CASSETTE_TAG))
        {
            var key = item.ReadTagString(CassetteHelper.CASSETTE_CONTENT);
            if (CookingTapeFilter.Own.Contains(key) && !TapeAvailable(key))
            {
                text.AddLine("本地录音未载入，播放时跳过。");
                text.AddLine("音源位置  Sounds/" + key.Substring(ModEntry.Id.Length + 1) + ".ogg");
                text.AddLine("也支持 WAV、MP3。放入后重启游戏。");
            }
            return;
        }
#endif
        if (IsFinishedFood(item) && item.unitCount == 1)
        {
            AppendFinishedDishTooltip(text, item);
            return;
        }

        if (IsWok(item) && item.unitCount == 1)
        {
            AppendWokTooltip(text, item);
            return;
        }

        if (item.identifier == PlateRackId)
        {
            int count = GetPlateRackCount(item);
            var color = count > 0 ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightGray;
            text.AddLine($"已收纳空盘：{count} / {PlateRackMax}", color: color);
            text.AddLine("空盘入架回温 · 点击取 1 只 · 拖到锅上直接装盘");
            return;
        }

#if COOKING_WALL
        if (item.identifier is CupRackId or BottleRackId)
        {
            int count = RackQuantity(item);
            string kind = item.identifier == CupRackId ? "空饮料杯" : "空饮料瓶";
            text.AddLine($"已收纳{kind}：{count} / {RackLimit(item)}", color: count > 0
                ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightGray);
            text.AddLine("点击取一只 · 拖入空容器补充 · 同款托架互拖合并库存");
            text.AddLine("装过饮料且仍有余液或自定义标签的容器请单独保存。");
            return;
        }
        if (spiceJars.TryGetValue(item, out var stock))
        {
            text.AddLine($"已装 {stock.childItems.Count}/{BottleLook.Max} 包，还可撒 {stock.childItems.Sum(SpiceLeft)} 次。");
            return;
        }
#endif
        AppendRawIngredientOrSeasoningTooltip(text, item);
    }

#if COOKING_WALL
    // A native item delegate can replace the builder after OnCreateTooltipEarly.
    // In that case only, re-attach this item's details to the replacement builder.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RichTextBuilder,WeakReference<GameItem>> drinkBuilders=new();
    [HarmonyLib.HarmonyPatch(typeof(ModSourceHelper),nameof(ModSourceHelper.CreateTooltip))]
    private static class SealedDrinkTooltip
    {
        [HarmonyLib.HarmonyPrefix, HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Last)]
        internal static void Prefix(RichTextBuilder __0, GameItem __1)
        {
            if (__0==null || __1==null) return;
            if (drinkBuilders.TryGetValue(__0,out var reference) && reference.TryGetTarget(out var shown) && ReferenceEquals(shown,__1)) return;
            AppendDrinkTooltip(__0,__1,replacement:true);
        }
    }

    private static readonly HashSet<string> drinkTooltipDiagnostics=new(StringComparer.Ordinal);
    private static void TraceDrinkHover(string branch,GameItem item,bool replacement,FinishedPortion? snapshot=null)
    {
        if (log==null || !drinkTooltipDiagnostics.Add(branch)) return;
        log.Log($"[DRINK_HOVER] branch={branch} id={item.identifier} path={(replacement?"replacement":"early")}"+
            (snapshot==null?"":$" ul={snapshot.WaterMicroliters+snapshot.OilMicroliters} score={snapshot.Score} kcal={snapshot.Calories}"));
    }

    // Cooking oil is a loose liquid, but it need not be a drink.
    private static bool AppendLooseOil(RichTextBuilder text,GameItem item)
    {
        long oil=item.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT));
        if(oil<=0||!ServingDetailsHeld())return false;
        var account=ReadVessel(item,new NativeVesselSnapshot(item));
        text.AddLine(IngredientOrigin.OilLine(account?.Material??new MaterialState(),oil));
        return true;
    }

    static partial void AppendCupHint(RichTextBuilder text,GameItem cup);

    private static bool AppendDrinkTooltip(RichTextBuilder text,GameItem item,bool replacement=false)
    {
        if (!WriteDrinkTooltip(text,item,replacement)) return false;
        // Native tooltip replacements can run before the mod footer. Record
        // all branches here, including stock and dressing in a bowl.
        drinkBuilders.Remove(text);
        drinkBuilders.Add(text,new WeakReference<GameItem>(item));
        return true;
    }

    private static bool WriteDrinkTooltip(RichTextBuilder text,GameItem item,bool replacement)
    {
        if(StarterState(item) is { } starter)
        {
            text.AddLine(StarterHint(starter));
            return true;
        }
        if(item.identifier==BowlId&&IsBowlDressing(item))
        {
            text.AddLine($"油醋汁 · {WaterHelper.GetCurrentCapacityUL(item)/1000m:0.###} mL");
            text.AddLine("拖到盘上淋汁 · 也可放冷拼调味格");
            return true;
        }
        if (TryReadSoup(item, out var soup))
        {
            var portion = soup.Portion;
            text.AddLine($"{soup.Label} · {portion.Score} 分 · {portion.Calories} kcal · 含碗 {soup.Price}₵");
#if COOKING_WALL
            if (WallPreview.OvernightHint(item) is { } overnight) text.AddLine(overnight);
            else text.AddLine("拖到锅上回汤 · 滚轮调量");
#endif
            if(portion.FishWaterUl>0)text.AddLine($"鱼肉熬汤 · {portion.TemperatureCelsius:0.#}°C");
            if (soup.ChillHint.Length > 0) text.AddLine(soup.ChillHint);
            if (soup.DustUnits > 0) text.AddLine(soup.Warning, color: RenderHandler.ColorPalette.LightOrange);
            if (soup.Risky) text.AddLine("混有危险成分或变质料。", color: RenderHandler.ColorPalette.LightRed);
            if (ServingDetailsHeld())
            {
                text.AddLine(soup.AddedSaltUnits > 0 ? "加过盐料。" : "没加盐料。");
                if(portion.OilMicroliters>0)text.AddLine(IngredientOrigin.OilLine(portion.Contents.Material,portion.OilMicroliters));
                foreach (var note in portion.ScoreNotes) text.AddLine(note);
            }
#if COOKING_DINER
            if (AtCounter() is {isBusinessComplete:false} guest && Worker(guest))
            {
                bool accepted = CanServe(guest, item, out var why);
                if(visits.TryGetValue(guest,out var atTable)&&atTable.Story!=null)
                    text.AddLine(DinerSubtitle(guest));
                else if(accepted&&atTable?.Courses is { } current)
                    text.AddLine(current.Suggestion);
                text.AddLine(accepted ? ServingCheckmark(guest,item,portion) : "× " + why,
                    color: accepted ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.LightRed);
            }
#endif
            return true;
        }
        bool sealedProduct=IsDrinkBottle(item);
        if (!sealedProduct && !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)) return false;
        bool cup=!sealedProduct && item.identifier==DrinkCupId;
        if (CupFruit(item) is { } fruit)
        {
            int price=item.GetCurrentChildValue(true,true,false,true);
            text.AddLine($"杯沿 · {fruit.GetDisplayName(true)}　另计 {price}₵");
            if (!IsSoldMeal(item)) text.AddLine("双击杯子拖出水果 · 倒饮料时留在原杯");
        }
        else if (cup && WaterHelper.GetCurrentCapacityUL(item)>0 && !string.IsNullOrEmpty(item.ReadTagString(VesselStateTag)) &&
                 item.parentInventory is { } port &&
                 CupOutlets.TryGetValue(port,out _)) text.AddLine("将水果拖到杯沿");
        if (cup) AppendCupHint(text,item);
        if (!sealedProduct && string.IsNullOrEmpty(item.ReadTagString(VesselStateTag)))
        {
            if (item.identifier is DrinkCupId or DrinkBottleId) TraceDrinkHover("no-ledger",item,replacement);
            return AppendLooseOil(text,item) || cup;
        }
#if COOKING_DINER
        var drink=sealedProduct?DishOnCounter(item):PreviewLooseDrink(item);
#else
        var drink=sealedProduct?ReadDrinkBottle(item):PreviewLooseDrink(item);
#endif
        if (drink is not { IsDrink:true })
        {
            TraceDrinkHover(sealedProduct?"invalid-seal":"no-preview",item,replacement);
            if (!sealedProduct) return AppendLooseOil(text,item) || cup;
            text.AddLine("灌装记录异常，暂时无法读取配方。",color:RenderHandler.ColorPalette.LightRed);
        }
        else
        {
            if (!sealedProduct && LooseVesselHint(item) is { } hint) text.AddLine(hint);
            bool originalCola=false;
            if (item.identifier == EarthColaId)
            {
                originalCola=TryVerifyEarthCola(item,out string ringError);
                text.AddLine(originalCola ? ColaHint : ringError);
            }
            var kind = sealedProduct ? ServingSummary.Kind.SealedDrink : ServingSummary.Kind.LooseDrink;
            RenderServing(text,drink.Score,ServingDetailsHeld()
                ? DrinkDetails.Describe(drink,item.unitValue,!sealedProduct,originalCola)
                : ServingSummary.Describe(drink,kind,item.unitValue,DinerOrdersEnabled));
            if(ServingDetailsHeld()&&drink.OilMicroliters>0)
                text.AddLine(IngredientOrigin.OilLine(drink.Contents.Material,drink.OilMicroliters));
            TraceDrinkHover(sealedProduct?"sealed":"loose",item,replacement,drink);
            if (replacement) TraceDrinkHover("replacement",item,true,drink);
#if COOKING_DINER
            if (sealedProduct && DinerOrdersEnabled && AtCounter() is {isBusinessComplete:false} buyer && Worker(buyer))
            {
                if (Meals.TryGetValue(buyer.identifier,out var meal) && !meal.Retirement && meal.Drink is { } order)
                    text.AddLine(order.BottleRequirement(drink));
                string why=PreviewServingForGuest(buyer,item,drink,out var nextDish);
                if(nextDish!=null)text.AddLine(nextDish);
                if (why=="" && buyer.identifier==GuestPrefix+CharterRule.Sponsor &&
                    CanArrange(PlayerStore.Instance) && CharterRule.Available(PlayerStore.Instance.ModData(),StoreStation.GetDayCounter()))
                    text.AddLine(drink.Score>=CharterRule.SampleScore ? "这杯成交后可引荐果园主。" :
                        $"采购员愿意买，样品引荐还差{CharterRule.SampleScore-drink.Score}分。");
                text.AddLine(why==""?ServingCheckmark(buyer,item,drink):"× "+why,
                    color:why==""?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed);
            }
#endif
        }
        return true;
    }
#endif

    private static decimal Percent(decimal amount,decimal total) =>
        total>0 ? decimal.Floor(amount/total*1000m)/10m : 0m;

    private static RenderHandler.ColorPalette ScorePalette(int score) => score switch
    {
        >= 150 => RenderHandler.ColorPalette.LightGreen,
        >= 100 => RenderHandler.ColorPalette.VeryLightGreen,
        >= 50 => RenderHandler.ColorPalette.LightOrange,
        _ => RenderHandler.ColorPalette.LightRed
    };

    private static void AppendFinishedDishTooltip(RichTextBuilder text, GameItem item)
    {
#if COOKING_WALL && COOKING_DINER
        var dish = DishOnCounter(item);
#else
        var dish = ReadServing(item);
#endif
        if (dish == null || dish.IsConsumed || dish.IsEmpty || dish.IsCharcoal) return;

        if (dish.IsSeasoningOnly || dish.SolidAmount <= 0)
        {
#if COOKING_DINER
            text.AddLine("纯调料/无主料：不能交给点餐食客", color: RenderHandler.ColorPalette.LightOrange);
#else
            text.AddLine("只有调料，没有主料。", color: RenderHandler.ColorPalette.LightOrange);
#endif
            return;
        }

        bool detailed = ServingDetailsHeld();
        string? coldStatus = null;
#if COOKING_WALL
        if (item.identifier == PlatedFoodId && ColdRecipe.Recipe(dish) is { } recipe)
            coldStatus = OvernightProduct(item) != recipe ? "即食冷拼" :
                recipe == ColdRecipe.Pudding ? "布丁已定型" : "酸根已入味";
        else if (item.identifier == PlatedFoodId && ColdRecipe.CurdPlate(dish)) coldStatus = "即食冷拼";
#endif
        if (detailed) AppendDishDetails(text,dish,coldStatus);
        else RenderServing(text,dish.Score,ServingSummary.Describe(dish,
            item.identifier == PlatedFoodId ? ServingSummary.Kind.Plate : ServingSummary.Kind.Bag,item.unitValue,DinerOrdersEnabled,coldStatus));

#if COOKING_WALL
        if(item.identifier==PlatedFoodId&&dish.ColdLayout==null&&dish.PlateCelsius is { } plate)
            text.AddLine($"餐盘 {plate:0.#}°C · 菜温 {dish.TemperatureCelsius:0.#}°C");
        if(item.identifier==PlatedFoodId&&!IsSoldMeal(item))
        {
            if(ItemMouseDragHandler.current?.GetCurrentItem() is GameItemElement held && PlatePair(held,item))
            {
                if(held.identifier==PlatedFoodId&&dish.ColdLayout==null&&ReadServing(held) is {ColdLayout:null})
                    text.AddLine("合盘 · 退一只空盘");
                else if(held.identifier==LadleId&&dish.ColdDressing is "sprinkle" or "drizzle"&&dish.ColdLayout!=null&&!dish.DressedPudding)
                    text.AddLine("拌匀后定型");
                else if(IsSpicePack(held.identifier)&&OvernightProduct(item)==null)
                    text.AddLine("只调这一盘 · 用 1 份");
            }
            else if(detailed)
            {
                if(dish.ProcessingHistory.Contains("拌匀"))text.AddLine("已拌匀");
                else if(dish.ColdDressing is "drizzle" or "sprinkle")text.AddLine(dish.ColdDressing=="drizzle"?"表面淋汁":"表面撒料");
                if(dish.ColdLayout==null)text.AddLine("拖调味料收尾 · 另一盘热菜可合盘");
            }
        }
        if (item.identifier == PlatedFoodId && WallPreview.OvernightHint(item) is { } overnight) text.AddLine(overnight);
#endif
        string plateLabel = ServingSummary.PlateLabel(dish);
#if COOKING_DINER
        // Live acceptance preview against the customer currently standing at the counter
        var guest = AtCounter();
        if (guest != null && !guest.isBusinessComplete && Worker(guest))
        {
            string refusal = PreviewServingForGuest(guest,item,dish,out var order);
            if (order!=null) text.AddLine(order,color:RenderHandler.ColorPalette.VeryLightCyan);
            if (string.IsNullOrEmpty(refusal))
                text.AddLine(ServingCheckmark(guest,item,dish),color:RenderHandler.ColorPalette.LightGreen);
            else
            {
#if COOKING_WALL
                if(Meals.TryGetValue(guest.identifier,out var meal))refusal=meal.RefusalHint(dish,refusal);
#endif
                text.AddLine($"× 前台【{guest.displayName}】拒收：{refusal}", color: RenderHandler.ColorPalette.LightRed);
            }
        }
        else if (!detailed) return;
        else if (item.identifier == PlatedFoodId)
        {
            text.AddLine(plateLabel + "：供点餐食客按单收购（普通杂货客不收）。");
        }
        else
        {
            text.AddLine("真空袋装：普通食品买家与接受打包的点餐食客均可收购。");
        }
#else
        if (detailed) text.AddLine(item.identifier == PlatedFoodId
            ? plateLabel + "，普通杂货客不收。" : "真空袋装，普通食品买家可收购。");
#endif
    }

    // Read the modifier only when building a native hover. Do not intercept shortcuts or drag events.
    private static bool ServingDetailsHeld() =>
        UnityEngine.Input.GetKey(UnityEngine.KeyCode.LeftAlt) || UnityEngine.Input.GetKey(UnityEngine.KeyCode.RightAlt);

    private static void RenderServing(RichTextBuilder text, int score, IEnumerable<DrinkDetails.Span> lines)
    {
        foreach(var part in lines)
        {
            var color=part.Color switch
            {
                DrinkDetails.Ink.Positive=>RenderHandler.ColorPalette.LightGreen,
                DrinkDetails.Ink.Negative=>RenderHandler.ColorPalette.LightRed,
                DrinkDetails.Ink.Energy=>RenderHandler.ColorPalette.VeryLightGreen,
                DrinkDetails.Ink.Rating=>ScorePalette(score),
                _=>RenderHandler.ColorPalette.None
            };
            if (part.Text.Length>0) text.Add(part.Text,color);
            if (part.End) text.NextLine();
        }
    }

    private static string? PairingComment(string note)
    {
        int points=note.LastIndexOf('(');
        if (points<=0 || !note.EndsWith(")",StringComparison.Ordinal) ||
            !int.TryParse(note.Substring(points+1,note.Length-points-2),out _)) return null;
        string name=note.Substring(0,points);
        int repeat=name.LastIndexOf('×');
        if (repeat>0 && int.TryParse(name.Substring(repeat+1),out int count) && count>0)
            name=name.Substring(0,repeat);
        return name switch
        {
            "茄果＋葱" => "葱香提起了红茄的酸甜。",
            "菌类＋谷物" => "谷物吸进了菌菇的鲜汁。",
            "谷物＋乳制品" => "谷香和奶香融在了一起。",
            "淀粉根＋蛋" => "松软的根块裹住了蛋香。",
            "饲料＋乳制品" => "奶味里透出一股饲料味。",
            "果制品＋内脏" => "果酱的甜味压不住内脏的腥气。",
            _ => null
        };
    }

    private static IEnumerable<string> ProcessDetailLines(FinishedPortion dish)
    {
#if !COOKING_DISABLE_PROCESS_DETAILS
        foreach(var share in dish.ProcessShares.Where(s=>s.Steps.Length>0))
        {
            string? last=share.Steps.LastOrDefault(step=>step is "蒸制" or "烘烤" or "烧烤" or "水煮" or "煎制" or "贴底煎" or "热油炒" or "加盖炖" or "浸水煮");
            yield return $"{share.Source} {share.Amount:0.###}份　{string.Join(" → ",share.Steps)}"+(last==null?"":$"（最近加热：{last}）");
        }
#endif
        yield break;
    }

    private static void AppendDishDetails(RichTextBuilder text, FinishedPortion dish, string? coldStatus)
    {
        var reward = CookingScore.Reward(dish.Score);
        text.Add($"评分 {dish.Score} 分 · 基准 100", ScorePalette(dish.Score));
        text.AddLine($"（售价倍率 ×{reward.Multiplier:0.##} · {reward.Comment}）");
        if (dish.ScoreNotes.Count > 0)
        {
            AppendScoreNotesLine(text, "评分明细：", dish.ScoreNotes,
                dish.Preparation.Any(p=>ServingSummary.Doneness(p)<100));
            foreach (string note in dish.ScoreNotes)
                if (PairingComment(note) is { } comment) text.AddLine(comment);
        }

        // Cook & char summary from Preparation
        if (coldStatus != null) text.AddLine(coldStatus);
        else if (dish.Preparation.Count > 0)
        {
            double avgMat = dish.Preparation.Average(ServingSummary.Doneness);
            double minMat = dish.Preparation.Min(ServingSummary.Doneness);
            double maxChar = dish.Preparation.Max(p => p.Charring);
            string charLabel = DescribeChar(maxChar);
            var charColor = maxChar >= 50
                ? RenderHandler.ColorPalette.LightRed
                : maxChar >= 25 ? RenderHandler.ColorPalette.LightOrange : RenderHandler.ColorPalette.VeryLightGreen;
            text.Add($"熟度：均 {ServingSummary.WholePercent(avgMat)}%（最低 {ServingSummary.WholePercent(minMat)}%） · ");
            text.AddLine($"焦化 {ServingSummary.WholePercent(maxChar)}%（{charLabel}）", color: charColor);
        }

        // Main ingredient tag percentages (directly matches customer ">=25%" checks)
        if (dish.SolidAmount > 0 && dish.SolidTags.Count > 0)
        {
            var tagEntries = dish.SolidTags
                .Where(kv => kv.Value > 0 && !InternalHelperTags.Contains(kv.Key))
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Take(8)
                .Select(kv => (Tag: kv.Key, Pct: Percent(kv.Value,dish.SolidAmount), Main:dish.IsMainIngredient(kv.Key)))
                .ToArray();
            if (tagEntries.Length > 0)
            {
                text.Add("主料占比：");
                for (int i = 0; i < tagEntries.Length; i++)
                {
                    if (i > 0) text.Add(" · ");
                    var e = tagEntries[i];
                    if (e.Main)
                        text.Add($"{e.Tag} {e.Pct}%✓", RenderHandler.ColorPalette.LightGreen);
                    else
                        text.Add($"{e.Tag} {e.Pct}%");
                }
                text.NextLine();
            }
        }

        // Taste profile
        AppendTastesLine(text, "风味构成：", dish.Tastes, dish.TotalTasteWeight);

        // Liquids & solid mass
        var liquidInfo = new List<string> { $"固体 {dish.SolidAmount:0.#} 份" };
        if (dish.WaterMicroliters > 0) liquidInfo.Add($"水 {FormatMl(dish.WaterMicroliters)}");
        if (dish.OilMicroliters > 0) liquidInfo.Add($"油 {FormatMl(dish.OilMicroliters)}");
        text.AddLine("配比：" + string.Join(" · ", liquidInfo));
        var origin=IngredientOrigin.ItemLine(dish);
        if(origin!="")text.AddLine(origin);
        if(dish.OilMicroliters>0)text.AddLine(IngredientOrigin.OilLine(IngredientOrigin.FreeOil(dish),dish.OilMicroliters));

        RenderServing(text,dish.Score,ServingSummary.Warnings(dish));
        var held=dish.Contents.Material.BoundLiquids.Values.Sum();
        if (held>0) text.AddLine($"固体含液 {held/1000m:0.###} mL");
        if (dish.Ingredients.Count > 0) text.AddLine("配方：" + string.Join("、",dish.Ingredients));
        var traces=dish.Tags.Keys.Where(Pan.IsResidue).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if (traces.Length>0) text.AddLine("残味：" + string.Join("、",traces));
        foreach(string line in ProcessDetailLines(dish))text.AddLine(line);
        if (dish.ProcessingHistory.Count > 0) text.AddLine("工艺：" + string.Join("、",dish.ProcessingHistory.Distinct()));
        foreach(var piece in dish.Preparation.Where(p=>p.Methods?.Order.Count>0))
            text.AddLine(piece.Name+" · "+string.Join(" → ",piece.Methods!.Order));
        foreach (var group in dish.Preparation.Where(p=>p.Dough!=null).GroupBy(p=>p.Dough!.Form))
        {
            var count=group.Sum(p=>p.Amount*p.Dough!.PiecesPerUnit);
            var fill=group.Where(p=>p.Dough!.Filled).ToArray();
            var center=fill.Length==0 ? "" : $" · 最低馅心熟度 {ServingSummary.WholePercent(fill.Min(p=>p.Dough!.FillCook))}%";
            text.AddLine($"{group.Key} ×{count:0.###} · 最低面皮熟度 {ServingSummary.WholePercent(group.Min(p=>p.Dough!.SkinCook))}%{center}");
        }
        var grilled=dish.Preparation.Where(p=>p.Faces!=null).ToArray();
        if(grilled.Length>0)
            text.AddLine($"离架时两面最低熟度 {ServingSummary.WholePercent(grilled.Min(p=>p.Faces!.A.Cook))}% / {ServingSummary.WholePercent(grilled.Min(p=>p.Faces!.B.Cook))}%");
    }

#if COOKING_DINER
    // Read the same unfilled slots as settlement. Hovering and withdrawing
    // an item never reserves a dish, counts a serving or changes a receipt.
    private static string ServingCheckmark(StoreClient guest,GameItem item,FinishedPortion dish)
    {
        string yes=$"✓ 符合前台【{guest.displayName}】";
#if COOKING_WALL
        if(!Meals.TryGetValue(guest.identifier,out var meal))return yes+"订单";
        visits.TryGetValue(guest,out var visit);
        if(TableFor(guest) is { } table)
            return HeldForDinner(item)?"✓ 已上桌 · 待结账":
                table.Draft?.Items.Any(row=>ReferenceEquals(row.Item,item))==true?"✓ 已预选 · 待确认":yes+"订单";
        if(visit?.Courses is {Closed:false} courses)
        {
            if(CourseRefusal(meal,courses,item,dish,out var eligible)!="")return yes;
            var stage=courses.Match(eligible);
            if(stage==Course.None)return "✓ 额外加单";
            string how=stage==Course.Main && meal.Substituted(dish)?"替代":stage==courses.Next?"照单":"换序";
            return $"✓ {how} · 计{MealCourses.Label(stage)}";
        }
        if(meal.Tasting&&meal.LeastCookedMeat(dish).Cook<100)return yes+" · 生肉试样";
        if(visit?.Story!=null||visit?.Lottery!=null||visit?.Plain!=null||meal.Supper||meal.Retirement||meal.Bulk||meal.Overnight||meal.Tasting)
            return yes+"订单";
        if(visit?.Menu is {Settled:false}||visit?.Previous!=null&&!visit.RememberedToday)return yes;
        if(visit!=null&&visit.Paid.Count>=meal.Plates+meal.Drinks)return "✓ 额外加单";
        if(meal.Multiple && visit!=null && (dish.IsDrink?visit.Drinks>=meal.Drinks:visit.Plates>=meal.Plates))
            return dish.IsDrink?"✓ 用饮品替菜":"✓ 用菜替饮品";
        return meal.Substituted(dish)?"✓ 替代菜也收":yes+" · 照单";
#else
        return yes+"订单";
#endif
    }

    private static string PreviewServingForGuest(StoreClient guest,GameItem item,FinishedPortion dish) =>
        PreviewServingForGuest(guest,item,dish,out _);

    private static string PreviewServingForGuest(StoreClient guest,GameItem item,FinishedPortion dish,out string? order)
    {
        order=null;
#if COOKING_WALL
        if (Meals.TryGetValue(guest.identifier, out var meal))
        {
            if(TableFor(guest) is { } table)
            {
                order=table.Order;
                if(HeldForDinner(item)||table.Draft?.Items.Any(x=>ReferenceEquals(x.Item,item))==true)return "";
                var issue=TableFoodIssue(table,item,dish);
                if(issue!="")return issue;
                long asking=item.GetNegociatedValue();
                if(asking is <=0 or >int.MaxValue)return "菜价无效";
                var food=new TableItem(item.uniqueId.ToString(),dish,(int)asking,item.identifier==PackagedFoodId,item.identifier==BowlId);
                var offer=table.Guest.Quote(table.Served.Select(x=>x.Food).Append(food));
                return offer.Accepted?"":offer.Reason;
            }
            if(PlainGuest(guest))
            {
                order=DinerSubtitle(guest);
                if(!dish.IngredientAmountsById.Any(p=>p.Value>0))order+="\n原料来源未登记";
                return PlainPreview(guest,item);
            }
            if(meal.Retirement)
            {
                order=DinerSubtitle(guest);
                return RetirementPreview(guest,item);
            }
            if(visits.TryGetValue(guest,out var lucky)&&lucky.Lottery!=null)
            {
                order=LotteryPreview(guest,item);
                return CanServe(guest,item,out var error)?"":error;
            }
            if(meal.Bulk)
            {
                order=DinerSubtitle(guest);
                return BulkPreview(guest,item)??"这餐已结束";
            }
            if(visits.TryGetValue(guest,out var visit)&&(visit.Story!=null||meal.Supper))
            {
                order=DinerSubtitle(guest);
                if(meal.Supper)return SupperPreview(guest,item);
                return CanServe(guest,item,out var why)?"":why;
            }
            if(visit?.Courses is { } courses)
            {
                order=courses.Next==Course.None?"已用餐完毕 · 可加单":"建议下一道　"+courses.Suggestion;
                return CanServe(guest,item,out var cause)?"":cause;
            }
            if (meal.Overnight||meal.Tasting)
            {
                order=meal.Request;
                return CanServe(guest,item,out var reasonForItem) ? "" : reasonForItem;
            }
            CanServe(guest,item,out string reason);
            order=OrderPreview(guest,dish,reason);
            if(order==null && reason=="" && visit?.Previous is { } old && !visit.RememberedToday &&
               SoldRecipe(guest,item) is { } current)
            {
                string change=old.Difference(current);
                order=change==""?"老样子":"可换菜 · "+change;
            }
            return reason;
        }
#endif
        var preview = LineWorker.Preview(dish, item.identifier == PackagedFoodId, 0, 0);
        return preview.Status == Decision.FullPrice ? "" : preview.Status.ToString();
    }
#endif

    // Native Build mutates TextSlice.isNewLine while wrapping. Cache only the
    // immutable commands, so one tooltip cannot corrupt another one's layout.
    private readonly struct TooltipLines
    {
        private readonly RichTextBuilder? native;
        private readonly List<(string? Text,RenderHandler.ColorPalette Color,bool End)>? lines;
        internal TooltipLines(bool record) { native=null; lines=new(40); }
        private TooltipLines(RichTextBuilder writer) { native=writer; lines=null; }
        public static implicit operator TooltipLines(RichTextBuilder writer)=>new(writer);
        internal void Add(string value,RenderHandler.ColorPalette color=RenderHandler.ColorPalette.None)
        {
            if(native!=null) native.Add(value,color); else lines!.Add((value,color,false));
        }
        internal void AddLine(string value,RenderHandler.ColorPalette color=RenderHandler.ColorPalette.None)
        {
            if(native!=null) native.AddLine(value,color:color); else lines!.Add((value,color,true));
        }
        internal void NextLine()
        {
            if(native!=null) native.NextLine(); else lines!.Add((null,RenderHandler.ColorPalette.None,true));
        }
        internal void Write(RichTextBuilder text)
        {
            foreach(var line in lines!)
                if(line.Text==null) text.NextLine();
                else if(line.End) text.AddLine(line.Text,color:line.Color);
                else text.Add(line.Text,line.Color);
        }
    }

    private sealed class PanHint
    {
        internal long Revision=-1;
        internal int Tier=-1, Pending, Count;
        internal TooltipLines Lines;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pan,PanHint> panHints=new();
    private static void AppendWokTooltip(RichTextBuilder text, GameItem wok)
    {
        if (!TryGetPan(wok, out var pan)) return;
#if COOKING_WALL
        int tier = WallPreview.MonitorTierForPan(wok);
#else
        int tier = 1;
#endif
        var basket=wok.identifier==SteamerId?wok:Basket(wok);
        if (basket!=null && TryGetPan(basket,out var top))
        {
            if (!ReferenceEquals(wok,basket))
            {
                text.AddLine($"下锅 {pan.IngredientCount}/6 · {Sensors.LowerPan(pan,tier>0)}");
            }
            text.AddLine($"蒸笼 {top.IngredientCount}/6 · {(top.IsCovered?"已盖盖":"未盖盖")}",color:RenderHandler.ColorPalette.LightYellow);
            foreach(var part in top.Ingredients)
            {
                var dough=part.PreviousPreparation.FirstOrDefault(p=>p.Dough!=null)?.Dough;
                string status=(tier>0 ? $"{part.Thermal.TemperatureCelsius:0}°C · " : "")+
                    (dough is { Filled:true } ? $"皮 {Sensors.QualitativeDoneness(dough.SkinCook)} · 馅 {Sensors.QualitativeDoneness(dough.FillCook)}"
                    : Sensors.QualitativeDoneness(dough?.Cook??part.Thermal.Maturity));
                text.AddLine($"{part.Slot}  {dough?.Form??part.Name} · {status}");
            }
            if (HasPendingServings(basket)) text.AddLine($"拖空盘取余份 · 剩 {AvailablePortionCount(basket)} 份");
            else if (top.IsCovered) text.AddLine("先揭盖，再操作蒸笼。");
            else text.AddLine(ReferenceEquals(wok,basket)?"装食材后架在煮锅、炖锅上。":"拖空盘装蒸菜 · 点蒸笼移开后操作下锅");
            return;
        }
        int count=AvailablePortionCount(wok);
        int pending = HasPendingServings(wok) ? count : 0;
        var entry=panHints.GetValue(pan,static _=>new PanHint());
        if(entry.Revision!=pan.DisplayRevision || entry.Tier!=tier || entry.Pending!=pending || entry.Count!=count)
        {
            var lines=new TooltipLines(true);
            BuildPanHint(lines,pan,tier,pending);
            if(tier>0 && pending==0 && count>0 && pan.Ingredients.Any(i=>i.IsPrepared && i.Contents.Material.ReheatCount>0))
            {
                // Only evaluate a detached batch when the cached recipe or the selected count changes.
                var first=StagePan(pan).FinishScored("回锅预估",count,recordPlating:false).FirstOrDefault();
                if(first!=null)lines.AddLine($"按实量重评 · 分 {count} 份 · 首份约 {first.Value}₵");
            }
            entry.Lines=lines;
            entry.Revision=pan.DisplayRevision;
            entry.Tier=tier;
            entry.Pending=pending;
            entry.Count=count;
        }
        entry.Lines.Write(text);
    }
    static partial void AppendSeasoningGuidance(TooltipLines text,Pan pan,bool detailed);
    static partial void AppendPortionGuidance(TooltipLines text,GameItem item);
    private static void BuildPanHint(TooltipLines text,Pan pan,int monitorTier,int pending)
    {
        if (pending > 0)
        {
            text.Add($"成品待盛：剩余 {pending} 份", RenderHandler.ColorPalette.LightGreen);
            text.AddLine("（拖空盘装菜，或拖厨余桶倒掉）");
            return;
        }

        string heatText = HeatGradeNames[Math.Clamp((int)pan.Heat, 0, HeatGradeNames.Length - 1)];
        if((pan.Heat==HeatLevel.Off||!pan.IsOnStove)&&pan.BodyTemperatureCelsius>45)heatText+=" · 余热";
        string coverText = pan.IsCovered ? " · 已盖盖" : "";
        if (pan.Ingredients.Count == 0 && pan.Seasonings.Count == 0 && pan.LiquidMicroliters == 0)
        {
            string tempLabel = monitorTier <= 0 ? Sensors.QualitativeHeat(pan.BodyTemperatureCelsius) : $"{pan.BodyTemperatureCelsius:0}°C";
            text.AddLine($"空锅（{tempLabel} · {heatText}{coverText}）");
            text.AddLine("用法：拖到灶圈 → 拖入食材与调料 → 点旋钮点火");
            return;
        }

        if (monitorTier <= 0)
        {
            text.AddLine($"锅态：{Sensors.QualitativeHeat(pan.BodyTemperatureCelsius)} · {heatText}{coverText}", color: RenderHandler.ColorPalette.LightYellow);
            if (pan.Ingredients.Count > 0)
            {
                var rows = pan.Positions;
                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    var ing = rows[i];
                    if (ing == null) continue;
                    var th = ing.Thermal;
                    var dough=ing.PreviousPreparation.FirstOrDefault(p=>p.Dough!=null)?.Dough;
                    string d = Sensors.QualitativeDoneness(dough?.Cook??th.Maturity);
                    string c = Sensors.QualitativeChar(th.Charring);
                    var statusColor = th.Charring >= 50 ? RenderHandler.ColorPalette.LightRed
                        : th.Charring >= 25 ? RenderHandler.ColorPalette.LightOrange
                        : (dough?.Cook??th.Maturity) >= 100 ? RenderHandler.ColorPalette.LightGreen
                        : RenderHandler.ColorPalette.None;
                    string label = dough!=null ? dough.Form+(dough.Broken?"·破皮":"") : ing.IsPrepared ? "复热菜" : $"{ing.Name}({CutGradeNames[Math.Clamp((int)ing.Cut, 0, CutGradeNames.Length - 1)]})";
                    text.Add($"· {label} ");
                    text.AddLine(string.IsNullOrEmpty(c) ? d : $"{d} · {c}", color: statusColor);
                }
            }
            text.AddLine(Sensors.QualitativeLiquid(pan.WaterMicroliters, pan.OilMicroliters));
            AppendSeasoningGuidance(text,pan,false);
            if (pan.Seasonings.Count > 0)
                text.AddLine("调料：" + string.Join("、", pan.Seasonings.Select(s => !s.IsDreamDust?s.Name:s.Name+(s.HasOverheated?"（已转化）":"（峰温超过60°C转化）"))));
            text.AddLine("拨维修站修好显示器(120₵)可看精确温度与评分明细", color: RenderHandler.ColorPalette.LightGray);
            text.AddLine("出锅：关火后拖【空盘】装菜（翻炒拖【炒勺】，废菜拖【厨余桶】）");
            return;
        }

        var eval = pan.PreviewScore();
        var evalReward = CookingScore.Reward(eval.Score);
        text.Add($"锅温 {pan.BodyTemperatureCelsius:0}°C · {heatText}{coverText} | ");
        text.Add($"预估 {eval.Score} 分", ScorePalette(eval.Score));
        text.AddLine($"（×{evalReward.Multiplier:0.##}）");

        var liveNotes = CookingScore.SummarizeMatches(eval.Matches);
        if (liveNotes.Length > 0)
            AppendScoreNotesLine(text, "基准 100 · 加减分：", liveNotes);
        else
            text.AddLine("加减分：基准 100（暂无搭配或扣分项）", color: RenderHandler.ColorPalette.LightGray);

        // Per-slot ingredient maturity & charring (top layer to bottom hot layer)
        if (pan.Ingredients.Count > 0)
        {
            var rows = pan.Positions;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var ing = rows[i];
                if (ing == null) continue;
                var th = ing.Thermal;
                string cutName = CutGradeNames[Math.Clamp((int)ing.Cut, 0, CutGradeNames.Length - 1)];
                var heatState=ing.PreviousPreparation.FirstOrDefault(p=>p.Dough!=null)?.Dough;
                string statusText=Sensors.QualitativeDoneness(heatState?.Cook??th.Maturity);
                string browning=Sensors.QualitativeChar(th.Charring);
                if (browning.Length>0) statusText+=" · "+browning;
                else if(monitorTier>=2 && th.Charring>=10) statusText+=" · 将焦";
                var statusColor=th.Charring>=50 ? RenderHandler.ColorPalette.LightRed :
                    th.Charring>=25 ? RenderHandler.ColorPalette.LightOrange :
                    (heatState?.Cook??th.Maturity)>=100 ? RenderHandler.ColorPalette.LightGreen : RenderHandler.ColorPalette.None;

                if(heatState!=null)
                    text.Add($"· {heatState.Form} {heatState.Surface:0}°C · ");
                else if (ing.IsPrepared)
                {
                    var srcs = ing.Sources.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();
                    string srcText = srcs.Length > 0 ? string.Join("、", srcs.Take(4)) : ing.Name;
                    text.Add($"· 复热菜({srcText}) {th.TemperatureCelsius:0}°C · ");
                }
                else
                {
                    text.Add($"· {ing.Name}({cutName}) {th.TemperatureCelsius:0}°C · ");
                }
                text.AddLine(statusText, color: statusColor);
                if (heatState is { } dough)
                    text.AddLine($"{dough.Form} · 皮 {Sensors.QualitativeDoneness(dough.SkinCook)}"+(dough.Filled
                        ? $" · 馅 {dough.Center:0}°C {Sensors.QualitativeDoneness(dough.FillCook)} · "+(dough.Broken?"已破裂":$"完整 {dough.Integrity:0}%"):""));
            }

            // Live main ingredient tag shares summed across active solid ingredients
            decimal solid = pan.SolidAmount;
            if (solid > 0)
            {
                var solidTags = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var ing in pan.Ingredients)
                {
                    foreach (var kv in ing.Contents.Material.SolidTags)
                    {
                        if (kv.Value <= 0 || InternalHelperTags.Contains(kv.Key)) continue;
                        solidTags[kv.Key] = solidTags.TryGetValue(kv.Key, out var cur) ? cur + kv.Value : kv.Value;
                    }
                }
                var tagEntries = solidTags
                    .OrderByDescending(kv => kv.Value)
                    .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                    .Take(6)
                    .Select(kv => (Tag: kv.Key, Pct: Percent(kv.Value,solid), Main:kv.Value>=solid/4m))
                    .ToArray();
                if (tagEntries.Length > 0)
                {
                    text.Add("主料占比：");
                    for (int i = 0; i < tagEntries.Length; i++)
                    {
                        if (i > 0) text.Add(" · ");
                        var e = tagEntries[i];
                        if (e.Main)
                            text.Add($"{e.Tag} {e.Pct}%✓", RenderHandler.ColorPalette.LightGreen);
                        else
                            text.Add($"{e.Tag} {e.Pct}%");
                    }
                    text.NextLine();
                }
            }
        }

        // Seasonings, tastes, and liquids
        if (pan.Seasonings.Count > 0)
            text.AddLine("调料：" + string.Join("、", pan.Seasonings.Select(s => !s.IsDreamDust?s.Name:s.Name+(s.HasOverheated?"（已转化）":"（峰温超过60°C转化）"))));
        AppendTastesLine(text, "当前风味：", pan.Tastes, pan.TotalTasteWeight);
        AppendSeasoningGuidance(text,pan,true);
        if (pan.WaterMicroliters > 0 || pan.OilMicroliters > 0)
        {
            string waterStr = monitorTier >= 2 && pan.WaterMicroliters > 0
                ? $"{FormatMl(pan.WaterMicroliters)}({pan.WaterTemperatureCelsius:0}°C)"
                : FormatMl(pan.WaterMicroliters);
            string oilStr = monitorTier >= 2 && pan.OilMicroliters > 0
                ? $"{FormatMl(pan.OilMicroliters)}({pan.OilTemperatureCelsius:0}°C)"
                : FormatMl(pan.OilMicroliters);
            text.AddLine($"液体：水 {waterStr} · 油 {oilStr}");
        }
        text.AddLine("出锅：关火后拖【空盘】装菜（翻炒拖【炒勺】，废菜拖【厨余桶】）");
    }

    private static void AppendRawIngredientOrSeasoningTooltip(RichTextBuilder text, GameItem item)
    {
        if (Seasonings.TryGetValue(item.identifier, out var seasoning))
        {
            string tastes = seasoning.Tastes.Count > 0
                ? string.Join(" · ", seasoning.Tastes.Select(kv => kv.Key))
                : "特殊调料";
            text.Add("【烹饪调料】", RenderHandler.ColorPalette.LightOrange);
            text.AddLine($"风味：{tastes}");
            if (IsSpicePack(item.identifier))
            {
                text.AddLine($"剩余 {SpiceLeft(item)}/{SpiceUses} 份，每次拖到锅上撒一份。");
                if (item.identifier is SaltId or PotassiumSaltId)
                    text.AddLine("调制放射性调味盐需用未开封的整包盐。");
            }
            return;
        }

        if (Oils.TryGetValue(item.identifier, out _))
        {
            text.Add("【烹饪用油】", RenderHandler.ColorPalette.LightOrange);
            text.AddLine("拖到锅上或右键「装备」后点锅倒油：每次 20 mL（Shift 倒 50 mL）");
            return;
        }

        if (item.identifier==FishFrame.Id) text.AddLine(item.ReadTagInt(ModEntry.Id+".fish_frame_pale")==1?"已熬淡":"还能出味");
        if (item.identifier=="coffee_bean") text.AddLine("先用榨汁机磨成咖啡粉，再用调饮机加水浸泡。");
        if (PantryFoods.TryGetValue(item.identifier, out var pantry))
        {
#if COOKING_WALL
            if (PearShipment.Hint(item) is { } shipment) text.AddLine(shipment);
#endif
            var visibleTags = (IsBatter(item) ? BatterTags : pantry.Tags).Where(t => !InternalHelperTags.Contains(t)).ToArray();
            if (visibleTags.Length > 0)
            {
                text.Add("【食材标签】", RenderHandler.ColorPalette.LightGreen);
                text.AddLine(string.Join(" / ", visibleTags));
            }
            if (pantry.Tastes != null && pantry.Tastes.Count > 0)
                text.AddLine("自带风味：" + string.Join(" · ", pantry.Tastes.Keys));
            AppendCutInfoIfCut(text, item);
            return;
        }

        if (IsFood(item) && !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
        {
            bool meat = item.IsTag("MEAT_TAG") || item.identifier.Contains("meat", StringComparison.OrdinalIgnoreCase);
            var nativeTags = NativeFoodProfiles.Tags(item, meat).Where(t => !InternalHelperTags.Contains(t)).ToArray();
            if (nativeTags.Length > 0)
            {
                text.Add("【食材标签】", RenderHandler.ColorPalette.LightGreen);
                text.AddLine(string.Join(" / ", nativeTags));
            }
            var nativeTastes = NativeFoodProfiles.Tastes(item.identifier, meat);
            if (nativeTastes != null && nativeTastes.Count > 0)
                text.AddLine("自带风味：" + string.Join(" · ", nativeTastes.Keys));
            AppendCutInfoIfCut(text, item);
        }
    }

    private static void AppendCutInfoIfCut(RichTextBuilder text, GameItem item)
    {
        if (IsDryFlour(item)) { text.AddLine(FlourUse(item)); return; }
        if (NonSolid(item)) { text.AddLine("无需切配，可直接入锅。"); return; }
        var cut = ReadCut(item);
        if (cut > CutLevel.Whole)
            text.AddLine($"【刀工】{(int)cut}/6 · {CutGradeNames[(int)cut]}", color: RenderHandler.ColorPalette.VeryLightCyan);
    }

    private static void AppendTastesLine(TooltipLines text, string prefix, IReadOnlyDictionary<string, decimal> tastes, decimal weight)
    {
        if (tastes == null || tastes.Count == 0 || weight <= 0)
        {
            text.AddLine(prefix + "清淡（无明显调味）");
            return;
        }
        var entries = tastes
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (Name: kv.Key, Ratio: kv.Value / weight))
            .ToArray();
        if (entries.Length == 0)
        {
            text.AddLine(prefix + "清淡（无明显调味）");
            return;
        }
        text.Add(prefix);
        for (int i = 0; i < entries.Length; i++)
        {
            if (i > 0) text.Add(" · ");
            var e = entries[i];
            if (e.Ratio > 4.0m)
                text.Add($"{e.Name} {e.Ratio:0.#}(过重)", RenderHandler.ColorPalette.LightRed);
            else
                text.Add($"{e.Name} {e.Ratio:0.#}");
        }
        text.NextLine();
    }

    private static void AppendScoreNotesLine(TooltipLines text, string prefix, IReadOnlyList<string> notes, bool underdone=false)
    {
        bool first=true;
        foreach(var row in CookingScore.DisplayRows(notes))
        {
            if(first)text.Add(prefix);
            first=false;
            for(int i=0;i<row.Length;i++)
            {
                if(i>0)text.Add(" · ");
                string label=underdone?row[i].Replace("烘烤熟透","烘烤加成"):row[i];
                text.Add(label,row[i].Contains("(+")?RenderHandler.ColorPalette.LightGreen:
                    row[i].Contains("(-")?RenderHandler.ColorPalette.LightRed:RenderHandler.ColorPalette.None);
            }
            text.NextLine();
        }
    }

    private static string DescribeChar(double charring) => charring switch
    {
        >= 85 => "已炭化",
        >= 50 => "重焦",
        >= 25 => "微焦",
        >= 10 => "焦香",
        _ => "无焦"
    };

    private static string FormatMl(long ul) =>
        ul < 1000 ? $"{ul} μL" : $"{ul / 1000.0:0.#} mL";
}
#endif
