namespace ProbablyStolenCooking.Core;

public sealed class CookingScoringRule
{
    public CookingScoringRule(string name, int points, Func<IngredientPortion, bool>? first = null,
        Func<IngredientPortion, bool>? second = null, Func<Pan, bool>? applies = null,
        int limit = Pan.IngredientCapacity, string? exclusiveGroup = null)
    {
        Name = Check.Name(name);
        Points = points;
        if (limit <= 0 || (first == null && second != null))
            throw new ArgumentException("A scoring rule must have a positive limit and a first selector for pairs.");
        First = first;
        Second = second;
        Applies = applies;
        Limit = limit;
        ExclusiveGroup = exclusiveGroup;
    }

    public string Name { get; }
    public int Points { get; }
    public Func<IngredientPortion, bool>? First { get; }
    public Func<IngredientPortion, bool>? Second { get; }
    public Func<Pan, bool>? Applies { get; }
    public int Limit { get; }
    public string? ExclusiveGroup { get; }
    internal int PairPriority { get; set; } = -1;
}

public static class CookingScore
{
    private const string BelowZero = "老鼠吃了这道菜，老鼠死了，死老鼠为这道菜提供了可食用部分";
    private const string AboveThreeHundred = "有人愿意坐超光速飞船只为来吃这道菜";

    private static readonly (int Maximum, decimal Multiplier, string Comment)[] rewards =
    {
        (-1, 0.05m, BelowZero),
        (24, 0.15m, "至少包装是可以回收的。"),
        (49, 0.35m, "在某些星球上，制作这种东西是违法的。"),
        (74, 0.60m, "如果下一顿饭还要等三天，可以考虑。"),
        (99, 0.85m, "食材生前应该有更好的归宿。"),
        (124, 1.45m, "很普通的一顿饭。"),
        (149, 1.85m, "有人愿意为它付钱。"),
        (174, 2.35m, "顾客开始询问明天还有没有。"),
        (199, 2.90m, "这家当铺为什么还在卖别的东西？"),
        (224, 3.50m, "隔壁餐厅正在调查你的原材料来源。"),
        (249, 4.20m, "有人愿意用一件祖传物品换取这道菜的配方。"),
        (274, 5.00m, "星港开始出现专程前来用餐的旅客。"),
        (300, 6.00m, "这道菜值得拥有自己的航线。"),
        (int.MaxValue, 7.50m, AboveThreeHundred)
    };

    public static IReadOnlyList<CookingScoringRule> AuthoredRules { get; } = Array.AsReadOnly(new CookingScoringRule[]
    {
        new("营养果＋熟肉", 10, RipeFruit, CookedMeat){PairPriority=1},
        new("熟度适宜", 5, item => RipeFruit(item) || CookedMeat(item)),
        new("熟肉 × 2", 10, CookedMeat, CookedMeat, limit: 1)
    });

    public static IReadOnlyList<CookingScoringRule> TrialRules { get; } = Array.AsReadOnly(AuthoredRules.Concat(
        new CookingScoringRule[]
        {
            new("熟鱼卵＋营养果", 10, item => CookedAs(item, "鱼卵"), RipeFruit){PairPriority=2},
            new("熟淀粉根＋熟肉", 10, item => CookedAs(item, "淀粉根"), CookedMeat){PairPriority=1},
            new("熟石头果＋熟淀粉根", 10, item => CookedAs(item, "石头果"), item => CookedAs(item, "淀粉根")){PairPriority=2},
            new("焦炭", -30, item => item.Thermal.CharLevel == CharLevel.Carbonized),
            new("重焦", -15, item => item.Thermal.CharLevel == CharLevel.Charred),
            new("全生", -30, applies: pan => pan.Ingredients.Count > 0 &&
                pan.Ingredients.All(item => !item.IsPrepared && item.Thermal.MaturityLevel == Doneness.Raw)),
            new("过咸", -15, applies: TooSalty)
        }).Concat(Pairings.Rules()).ToArray());

    private static readonly CookingScoringRule[] rankedTrialPairs=Pairings.Rank(TrialRules);
    private const decimal SaltLimit=1.5m;
    private static decimal Salinity(Pan pan)=>pan.TotalTasteWeight>0
        ?pan.Tastes.GetValueOrDefault("咸味")/pan.TotalTasteWeight:0m;
    internal static bool TooSalty(Pan pan)=>Salinity(pan)>SaltLimit;
    internal static string SaltNotice(Pan pan)=>TooSalty(pan)?"已过咸 · −15 分，添水或配菜可冲淡":
        Salinity(pan)>=SaltLimit-.05m?"将过咸 · 再收汁可能过线":"";

    public static CookingScoreDetails Evaluate(Pan pan, IEnumerable<CookingScoringRule>? rules = null)
    {
        if (pan == null)
            throw new ArgumentNullException(nameof(pan));
        var physical=pan;
        pan = pan.ForScoring();
        var ingredients = pan.Ingredients.OrderBy(item => item.Slot).ToArray();
        var matches = new List<CookingScoreMatch>();
        var claimedGroups = new HashSet<string>();
        var activeRules = rules==null || ReferenceEquals(rules,TrialRules) ? TrialRules : rules.ToArray();
        var ranked = ReferenceEquals(activeRules,TrialRules)?rankedTrialPairs:Pairings.Rank(activeRules);
        foreach (var rule in activeRules)
        {
            if (rule.Applies?.Invoke(pan) == false ||
                (rule.ExclusiveGroup != null && claimedGroups.Contains(rule.ExclusiveGroup)))
                continue;
            if (MatchRule(rule, ranked, ingredients, matches) && rule.ExclusiveGroup != null)
                claimedGroups.Add(rule.ExclusiveGroup);
        }
        if(rules==null)
        {
            physical.ScoreDough(matches);
            physical.ScoreDryHeat(matches);
        }
        return new CookingScoreDetails(matches);
    }

    // Track fractional quantities. A divided ingredient has only its actual share of
    // a reward. Round once per rule, so reuniting thirds does not lose points.
    private static bool MatchRule(CookingScoringRule rule, CookingScoringRule[] ranked, IngredientPortion[] ingredients, List<CookingScoreMatch> matches)
    {
        if (rule.First == null)
        {
            matches.Add(new CookingScoreMatch(rule.Name, rule.Points));
            return true;
        }
        decimal matched = 0;
        decimal earned=0;
        int credited = 0;
        void Credit(decimal quantity,IngredientPortion a,IngredientPortion? b=null)
        {
            decimal used = Math.Min(quantity, rule.Limit - matched);
            earned+=b==null?rule.Points*used:Pairings.BestCredit(rule,ranked,a,b,matched,used);
            matched += used;
            int total = (int)decimal.Round(earned, 0, MidpointRounding.AwayFromZero);
            // Keep all fractions for the hover, even if a small fragment
            // earned no new integer point. The score and its slots stay intact.
            if (total != credited)
                matches.Add(new CookingScoreMatch(rule.Name, total - credited, b==null?new[]{a.Slot}:new[]{a.Slot,b.Slot})
                    { Units = credited == 0 ? matched : used });
            else if (credited != 0)
                matches[matches.Count-1].Units += used;
            credited = total;
        }

        // The old pair search used one bit per physical slot. Expanded dishes
        // can exceed 32 components. Pair exclusive sides before flexible ones.
        Queue<(IngredientPortion Item,decimal Amount)>? left=null,right=null,both=null;
        foreach (var item in ingredients)
        {
            bool a = rule.First(item);
            bool b = rule.Second?.Invoke(item) == true;
            if (!a && !b) continue;
            if (rule.Second == null)
            {
                decimal amount = Math.Min(item.SolidAmount, rule.Limit - matched);
                while (amount > 0)
                {
                    Credit(Math.Min(1m, amount), item);
                    amount -= 1m;
                }
                if (matched == rule.Limit) break;
                continue;
            }
            var queue=a && b ? (both ??= new()) : a ? (left ??= new()) : (right ??= new());
            queue.Enqueue((item,item.PairingAmount ?? item.SolidAmount));
        }
        if (rule.Second == null) return matched > 0;
        if (left!=null && right!=null) Pair(left,right);
        if (both==null) return matched>0;
        if (left!=null) Pair(left,both);
        if (right!=null) Pair(right,both);

        // Flexible units can fill either side. Pack fragments into distinct
        // units first, otherwise two halves of one meat would count as two.
        decimal pending = 0;
        IngredientPortion? first = null;
        while (both.Count > 0 && matched < rule.Limit)
        {
            var (food, amount) = both.Dequeue();

            while (amount > 0 && matched < rule.Limit)
            {
                if (pending == 0) first = food;
                decimal take = Math.Min(amount, 2m - pending);
                pending += take;
                amount -= take;
                if (pending == 2)
                {
                    if(!Pairings.HasPreferred(rule,ranked,first!,food))Credit(1, first!, food);
                    pending = 0;
                }
                else if (both.Count == 0 && pending > 1 && !Pairings.HasPreferred(rule,ranked,first!,food))
                    Credit(pending - 1, first!,food);
            }
        }
        return matched > 0;

        void Pair(Queue<(IngredientPortion Item, decimal Amount)> a, Queue<(IngredientPortion Item, decimal Amount)> b)
        {
            while (a.Count > 0 && b.Count > 0 && matched < rule.Limit)
            {
                var x = a.Dequeue();
                // Bypass just the overlapping pair. Keep the other side
                // available for a distinct ingredient further down the queue.
                int tries=b.Count;
                while(tries>0 && Pairings.HasPreferred(rule,ranked,x.Item,b.Peek().Item))
                {
                    b.Enqueue(b.Dequeue());
                    tries--;
                }
                if(tries==0)continue;
                var y = b.Dequeue();
                decimal take = Math.Min(1m, Math.Min(x.Amount, y.Amount));
                Credit(take, x.Item, y.Item);
                if (x.Amount > take) a.Enqueue((x.Item, x.Amount - take));
                if (y.Amount > take) b.Enqueue((y.Item, y.Amount - take));
            }
        }
    }

    public static (decimal Multiplier, string Comment) Reward(int score)
    {
        var reward = rewards.First(range => score <= range.Maximum);
        return (reward.Multiplier, reward.Comment);
    }

    public static string[] SummarizeMatches(IReadOnlyList<CookingScoreMatch> matches)
    {
        if (matches == null || matches.Count == 0) return Array.Empty<string>();
        return matches
            .GroupBy(m => m.Rule, StringComparer.Ordinal)
            .Select(g => (Name: g.Key, Count: decimal.Round(g.Sum(x => x.Units),12), Total: g.Sum(x => x.Points)))
            .Where(x => x.Total != 0)
            .OrderByDescending(x => x.Total > 0)
            .ThenByDescending(x => Math.Abs(x.Total))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .Select(x =>
            {
                string sign = x.Total > 0 ? "+" : "";
                return x.Count > 1 && x.Count == decimal.Truncate(x.Count)
                    ? $"{x.Name}×{x.Count:0}({sign}{x.Total})" : $"{x.Name}({sign}{x.Total})";
            })
            .ToArray();
    }

    // Only compact the tooltip. Full rule names and values stay in the save.
    public static IEnumerable<string[]> DisplayRows(IReadOnlyList<string> notes)
    {
        var sums=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(string note in notes)
        {
            int split=note.LastIndexOf('(');
            if(split<1 || !note.EndsWith(")",StringComparison.Ordinal) ||
                !int.TryParse(note.Substring(split+1,note.Length-split-2),out int points))
            {
                // Preserve unknown legacy text verbatim.
                yield return new[]{note};
                continue;
            }
            string name=note.Substring(0,split);
            sums[name]=sums.GetValueOrDefault(name)+points;
        }
        static string Show(string name,int points)=>$"{name}({points:+0;-0;0})";
        var dough=new List<string>();
        foreach(var key in new[]{"面皮火候","馅心火候"})
            if(sums.TryGetValue(key,out int points))
            {
                dough.Add(Show(key,points));
                sums.Remove(key);
            }
        if(dough.Count>0)yield return dough.ToArray();
        foreach(int sign in new[]{1,-1})
        {
            var group=sums.Where(kv=>Math.Sign(kv.Value)==sign).OrderByDescending(kv=>Math.Abs(kv.Value)).ToArray();
            if(group.Length==0)continue;
            var row=new List<string>{Show(group[0].Key,group[0].Value)};
            if(group.Length==2)row.Add(Show(group[1].Key,group[1].Value));
            if(group.Length>2)row.Add(Show($"另{group.Length-1}项",group.Skip(1).Sum(kv=>kv.Value)));
            yield return row.ToArray();
        }
    }

    public static int RoastedMeatStew(Pan pan) => RoastedMeatStewDetails(pan).Score;
    public static CookingScoreDetails RoastedMeatStewDetails(Pan pan) => Evaluate(pan, AuthoredRules);

    public static string? ExtremeComment(int score) => score switch
    {
        < 0 => BelowZero, > 300 => AboveThreeHundred, _ => null
    };

    private static bool RipeFruit(IngredientPortion portion) =>
        !portion.IsPrepared && (portion.Name == "营养果" || portion.TagAmounts.ContainsKey("营养果"))
        && portion.Thermal.Maturity >= 80 && portion.Thermal.CharLevel < CharLevel.PartlyCharred;

    private static bool CookedMeat(IngredientPortion portion) =>
        !portion.IsPrepared && (portion.Name == "肉" || portion.TagAmounts.ContainsKey("肉") || portion.TagAmounts.ContainsKey("肉类"))
        && portion.Thermal.Maturity >= 100 && portion.Thermal.CharLevel < CharLevel.PartlyCharred;

    private static bool CookedAs(IngredientPortion portion, string type) =>
        !portion.IsPrepared && (portion.Name == type || portion.TagAmounts.ContainsKey(type))
        && portion.Thermal.Maturity >= 100 && portion.Thermal.CharLevel < CharLevel.PartlyCharred;
}
