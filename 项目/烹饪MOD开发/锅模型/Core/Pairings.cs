namespace ProbablyStolenCooking.Core;

internal static class Pairings
{
    // A pairing pays once per pan. Two selectors must match separate portions, which can share a slot.
    private static readonly (string A, string B, int Points)[] pairs =
    {
        // Classic noodle, meat, egg, vegetable & mushroom pairings
        ("面条","肉",20), ("面条","蛋",18), ("面条","叶菜",16), ("面条","葱",12),
        ("面条","菌类",16), ("肉","菌类",20), ("肉","叶菜",16), ("肉","葱",18),
        ("肉","蛋",12), ("葱","蛋",20), ("菌类","蛋",15), ("叶菜","菌类",16),
        ("叶菜","蛋",12), ("茄果","蛋",24), ("茄果","肉",16), ("茄果","面条",18),
        // Common-sense broad category pairings
        ("主食","肉",16), ("主食","蛋",14), ("主食","蔬菜",12), ("淀粉根","蔬菜",12),
        ("鱼","蔬菜",14), ("鱼","菌类",16), ("鱼","蛋",12), ("豆类","葱",14), ("豆类","蔬菜",12),
        // Grains, legumes, offal, seafood, roots & desserts
        ("谷物","豆类",18), ("粉末","豆类",12), ("主食","发酵",14), ("豆类","菌类",16),
        ("豆类","血制品",16), ("血制品","葱",18), ("血制品","内脏",20), ("内脏","草本",20),
        ("鱼","草本",18), ("鱼","葱",14), ("鱼","发酵",16), ("鱼卵","主食",20),
        ("淀粉根","菌类",20), ("块茎","脂肪",16), ("水果","乳制品",20),
        ("水果","甜品",18), ("水果","荚果",14), ("乳制品","果制品",16), ("荚果","乳制品",14),
        ("晶体","甜品",16), ("梦系","记忆",24), ("苔藓","果制品",12),
        ("茄果","葱",14), ("菌类","谷物",16), ("谷物","乳制品",20), ("淀粉根","蛋",5),
        ("饲料","乳制品",-28), ("果制品","内脏",-24),
        // Dark-food / clashing flavor conflicts
        ("甜品","内脏",-30), ("甜品","血制品",-26), ("甜品","鱼",-24), ("甜品","葱",-18),
        ("水果","内脏",-24), ("水果","血制品",-22), ("水果","鱼",-18),
        ("乳制品","内脏",-24), ("乳制品","血制品",-22), ("乳制品","鱼",-20),
        ("晶体","血制品",-20), ("饲料","甜品",-28), ("船体附着物","乳制品",-20)
    };

    private static readonly CookingScoringRule[] ingredientPairs=pairs.Select(p=>
        new CookingScoringRule(p.A+"＋"+p.B,p.Points,
            item=>p.Points>0 ? Ready(item,p.A) : !item.IsPrepared && item.TagAmounts.ContainsKey(p.A),
            item=>p.Points>0 ? Ready(item,p.B) : !item.IsPrepared && item.TagAmounts.ContainsKey(p.B),limit:1)
            {PairPriority=p.Points>0?Specificity(p.A)+Specificity(p.B):-1}).ToArray();
    private static readonly CookingScoringRule[] negativePairs=ingredientPairs.Where(p=>p.Points<0).ToArray();

    // A single physical combination cannot be both fish + onion and the
    // broader meat + onion or fish + vegetable. An independent cucumber or
    // cut of meat can still earn its own pairing. Process bonuses stay separate.
    private static int Specificity(string tag)=>tag is "主食" or "肉" or "蔬菜"?0:1;
    // Include the older named pairings too. Resolve the name and the amount
    // independently: a more specific name never reduces the earned reward.
    internal static CookingScoringRule[] Rank(IEnumerable<CookingScoringRule> active) =>
        active.Where(rule=>rule.PairPriority>=0).OrderByDescending(rule=>rule.PairPriority)
            .ThenByDescending(rule=>rule.Points).ToArray();

    private static bool Matches(CookingScoringRule rule,IngredientPortion a,IngredientPortion b) =>
        (rule.First!(a) && rule.Second!(b)) || (rule.First!(b) && rule.Second!(a));

    internal static bool HasPreferred(CookingScoringRule rule,CookingScoringRule[] ranked,
        IngredientPortion first,IngredientPortion second)
    {
        if(rule.PairPriority<0)return false;
        foreach(var other in ranked)
        {
            if(ReferenceEquals(other,rule))break;
            if(Matches(other,first,second))return true;
        }
        return false;
    }

    // Some original pairings allow several portions. A one-per-pan broad
    // pairing can improve the first portion only, not every repeated serving.
    internal static decimal BestCredit(CookingScoringRule rule,CookingScoringRule[] ranked,
        IngredientPortion first,IngredientPortion second,decimal matched,decimal amount)
    {
        decimal credit=rule.Points*amount;
        if(rule.PairPriority<0)return credit;
        foreach(var other in ranked)
        {
            if(other.Points<=rule.Points || matched>=other.Limit || !Matches(other,first,second))continue;
            decimal eligible=Math.Min(amount,other.Limit-matched);
            credit=Math.Max(credit,rule.Points*amount+(other.Points-rule.Points)*eligible);
        }
        return credit;
    }

    private static readonly HashSet<string> helperTags = new(StringComparer.Ordinal)
    {
        "可取出", "易碎", "半固体", "黏稠", "下层区", "成分存疑", "加工品", "深加工",
        "罐头", "动物来源", "边角料", "已中和", "来源不明"
    };

    private static bool Ready(IngredientPortion item, string tag) =>
        !item.IsPrepared && item.TagAmounts.ContainsKey(tag) && item.Thermal.Maturity >= 100 &&
        item.Thermal.CharLevel < CharLevel.PartlyCharred;

    private static bool Taste(Pan pan, string taste, decimal low, decimal high) =>
        pan.TotalTasteWeight > 0 && pan.Tastes.TryGetValue(taste, out var amount) &&
        amount / pan.TotalTasteWeight > low && amount / pan.TotalTasteWeight <= high;

    private static bool IsFryPan(Pan pan) => pan.Kind is PanKind.FryingPan or PanKind.Wok;
    internal const long SoupThreshold=150000;
    internal static bool HasSoupVolume(Pan pan)=>pan.WaterMicroliters>=SoupThreshold;
    internal static string SoupNotice(Pan pan)
    {
        if(!IsSoupPan(pan) || pan.WaterMicroliters==0 || pan.WaterMicroliters>SoupThreshold+50000)return "";
        return (HasSoupVolume(pan)?"余汤达线":"余汤不足")+
            $" · 浓汤入味、汤鲜油润都需至少 {SoupThreshold/1000} mL 水";
    }

    private static bool IsSoupPan(Pan pan) => pan.Kind is PanKind.StewPot or PanKind.BoilingPot;

    private static bool HasCookedSolid(Pan pan) =>
        pan.Ingredients.Any(i => !i.IsPrepared && i.Thermal.Maturity >= 80 && i.Thermal.CharLevel < CharLevel.PartlyCharred);

    private static bool HasSpecialtyOil(Pan pan) =>
        pan.BrothTags.Keys.Any(k => k is "菌香油" or "原生动物油" or "原生植物油" or "藻油");

    private static decimal Fibre(Pan pan) => pan.SolidAmount<=0 ? 0 :
        pan.Ingredients.Where(i=>i.TagAmounts.ContainsKey("榨汁残渣")).Sum(i=>i.SolidAmount)/pan.SolidAmount;

    private static decimal RawCount(Pan pan) => pan.SolidAmount;

    private static int DistinctRawNames(Pan pan) =>
        pan.Ingredients.Where(i=>!i.IsPrepared).GroupBy(Identity,StringComparer.Ordinal)
            .Count(g=>g.Sum(i=>i.SolidAmount)>=.25m);

    private static string Identity(IngredientPortion ingredient)
    {
        if(!ingredient.TagAmounts.ContainsKey("绞馅") || !ingredient.Name.Contains("馅"))return ingredient.Name;
        // Older mince may lack per-source names. Use the original food labels,
        // excluding changes of texture, so another cut cannot add a new kind.
        return string.Join("/",ingredient.Tags.Where(t=>!helperTags.Contains(t) &&
            t is not ("粗馅" or "细馅" or "绞馅")).OrderBy(t=>t,StringComparer.Ordinal));
    }

    // These rules contain only ingredient selectors. Reuse the same fragment
    // matching and rounding before applying a whole-pan structure modifier.
    private static bool HasDarkConflict(Pan pan) => pan.Ingredients.Count>=2 &&
        CookingScore.Evaluate(pan,negativePairs).Matches.Count!=0;

    private static bool HasDominantTag(Pan pan)
    {
        decimal solid = pan.SolidAmount;
        if (solid <= 0) return false;
        var sums = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var ing in pan.Ingredients)
        {
            foreach (var kv in ing.TagAmounts)
            {
                if (kv.Value <= 0 || helperTags.Contains(kv.Key)) continue;
                sums[kv.Key] = sums.TryGetValue(kv.Key, out var cur) ? cur + kv.Value : kv.Value;
            }
        }
        return sums.Values.Any(v => v >= solid / 4m);
    }

    public static IEnumerable<CookingScoringRule> Rules()
    {
        // 1. Ingredient-to-ingredient pairings & dark conflicts
        foreach (var pair in ingredientPairs) yield return pair;

        // 2. Spoiled / junk material penalties
        foreach (var (tag, points) in new[] { ("腐烂",-60), ("腐败",-40), ("变质",-25),
            ("生产废渣",-15), ("饲料",-12), ("船体附着物",-12) })
            yield return new(tag, points, item => !item.IsPrepared && item.TagAmounts.ContainsKey(tag));

        // 3. Taste synergy rules
        yield return new("咸味主食", 12, item => Ready(item, "主食"),
            applies: pan => Taste(pan, "咸味", 0.1m, 0.8m), limit: 1);
        yield return new("酸味解腻", 14, item => Ready(item, "脂肪"),
            applies: pan => Taste(pan, "酸味", 0.05m, 0.6m), limit: 1);
        yield return new("辣味合成肉", 15, item => Ready(item, "肉") && item.TagAmounts.ContainsKey("合成蛋白"),
            applies: pan => Taste(pan, "辣味", 0.05m, 0.7m), limit: 1);
        yield return new("微苦甜品", 14, item => Ready(item, "甜品"),
            applies: pan => Taste(pan, "苦味", 0m, 0.3m), limit: 1);
        yield return new("过苦甜品", -20, item => !item.IsPrepared && item.TagAmounts.ContainsKey("甜品"),
            applies: pan => Taste(pan, "苦味", 0.3m, decimal.MaxValue), limit: 1);

        // 4. Oil & Water rules tailored to pan kind
        yield return new("油润生香", 12,
            applies: pan => IsFryPan(pan) && HasCookedSolid(pan) && pan.OilMicroliters is >= 10000 and <= 80000,
            exclusiveGroup: "oil_fry");
        yield return new("干锅无油", -12,
            applies: pan => IsFryPan(pan) && !pan.OnlyBread && pan.Ingredients.Count > 0 && pan.OilMicroliters < 5000 &&
                pan.WaterMicroliters < 15000 && !pan.Ingredients.Any(i => i.TagAmounts.ContainsKey("脂肪")),
            exclusiveGroup: "oil_fry");
        yield return new("油腻过重", -10,
            applies: pan => IsFryPan(pan) && pan.Ingredients.Count > 0 && pan.OilMicroliters > 100000,
            exclusiveGroup: "oil_fry");
        yield return new("特色风味油", 5,
            applies: pan => IsFryPan(pan) && HasCookedSolid(pan) && pan.OilMicroliters >= 10000 && HasSpecialtyOil(pan));
        yield return new("水汪汪", -8,
            applies: pan => IsFryPan(pan) && pan.Ingredients.Count > 0 && pan.WaterMicroliters > 160000);

        yield return new("浓汤入味", 15,
            applies: pan => IsSoupPan(pan) && HasCookedSolid(pan) && HasSoupVolume(pan) && (pan.HasBroth || !pan.OnlyBread),
            exclusiveGroup: "soup_base");
        yield return new("干烧汤锅", -15,
            applies: pan => IsSoupPan(pan) && pan.Ingredients.Count > 0 && pan.BoiledDry,
            exclusiveGroup: "soup_base");
        yield return new("汤鲜油润", 8,
            applies: pan => IsSoupPan(pan) && HasCookedSolid(pan) && HasSoupVolume(pan) &&
                (pan.HasBroth || pan.OilMicroliters >= 10000));

        // 5. Ingredient variety & structure rules (single-item spam vs balanced vs chaotic hodgepodge)
        yield return new("食材单一", -12,
            applies: pan => RawCount(pan) >= 3 && DistinctRawNames(pan) == 1 && !pan.HasFilledDough,
            exclusiveGroup: "diversity");
        yield return new("杂烩失衡", -18,
            applies: pan => DistinctRawNames(pan) >= 5 && (!HasDominantTag(pan) || HasDarkConflict(pan)),
            exclusiveGroup: "diversity");
        yield return new("压榨残渣为主，干涩粗糙", -55, applies: pan=>Fibre(pan)>=.5m);
        yield return new("残渣偏多", -18, applies: pan=>Fibre(pan) is >=.25m and <.5m);
        yield return new("不可食残渣", -140, applies: pan=>pan.Ingredients.Any(i=>i.Tags.Contains("榨汁残渣")
            && i.Tags.Any(k=>k is "异物" or "工业" or "有毒" or "腐败" or "垃圾" or "变质" or "腐烂")));
        yield return new("层次丰富", 18,
            applies: pan => Fibre(pan)<.25m && DistinctRawNames(pan) == 4 && HasCookedSolid(pan) && !HasDarkConflict(pan),
            exclusiveGroup: "diversity");
        yield return new("结构均衡", 10,
            applies: pan => Fibre(pan)<.25m && DistinctRawNames(pan) is 2 or 3 && HasCookedSolid(pan) && !HasDarkConflict(pan),
            exclusiveGroup: "diversity");

        // 6. Knife work bonus (rewards using the cutting board)
        yield return new("精妙刀工", 10,
            applies: pan => pan.Ingredients.Any(i => !i.IsPrepared && i.Cut >= CutLevel.FinelyChopped &&
                i.Thermal.Maturity >= 80 && i.Thermal.CharLevel < CharLevel.PartlyCharred),
            exclusiveGroup: "knife");
        yield return new("刀工利落", 6,
            applies: pan => pan.Ingredients.Any(i => !i.IsPrepared && i.Cut >= CutLevel.RoughChopped &&
                i.Thermal.Maturity >= 80 && i.Thermal.CharLevel < CharLevel.PartlyCharred),
            exclusiveGroup: "knife");
    }
}
