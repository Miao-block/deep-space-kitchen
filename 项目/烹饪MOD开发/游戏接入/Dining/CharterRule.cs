#if COOKING_WALL && COOKING_DINER
namespace ProbablyStolenCooking.Dining;

// The deed unlocks an invitation path, not another paid career rank.
// Store day numbers, never cash or a second copy of the game's ownership flag.
internal static class CharterRule
{
    internal const int Reputation = 160, SampleScore = 280, CabinInterval = 3, SampleDays = 14;
    internal const string Sponsor = "juice_cabin", Visitor = "juice_charter";
    private const string Invited = "cooking_wok_prototype.charter.invited.v1";
    private const string Dated = "cooking_wok_prototype.charter.dated.v2";
    private const string Visited = "cooking_wok_prototype.charter.visited.v1";

    internal static int Pending(Dictionary<string,string> data) =>
        data.TryGetValue(Invited,out var raw) && int.TryParse(raw,out int day) && day>0 ? day : 0;

    internal static bool Inherited(Dictionary<string,string> data)=>Pending(data)>0&&!data.ContainsKey(Dated);
    internal static int EffectiveDay(Dictionary<string,string> data,int today)
    {
        var pending=Pending(data);
        return pending>0&&data.ContainsKey(Dated)&&today-pending>=SampleDays ? 0 : pending;
    }
    private static void ClearPending(Dictionary<string,string> data)
    {
        data.Remove(Invited);
        data.Remove(Dated);
    }

    internal static bool Eligible(int tier, bool paid, int cert, int reputation) =>
        tier >= 3 && paid && cert >= 3 && reputation >= Reputation;

    // Use the active templates, never today's random seats or the displayed permit.
    private static bool HasSponsor(Meal[] roster) => Array.Exists(roster, m => m.Id == Sponsor && m.Drink != null);
    private static bool HasVisitor(Meal[] roster) => Array.Exists(roster, m => m.Id == Visitor && m.Drink?.Charter == true);
    internal static bool CanIntroduce => HasSponsor(Meal.All) && HasVisitor(Meal.All);

    internal static bool HasLiveInvitation(Dictionary<string,string> data) => Pending(data)>0 && HasVisitor(Meal.All);

    private static bool NoVisitToday(Dictionary<string,string> data, int day) =>
        !data.TryGetValue(Visited,out var raw) || !int.TryParse(raw,out int last) || last<day;

    private static bool SlotOpen(Dictionary<string,string> data, int day) => EffectiveDay(data,day)==0 && NoVisitToday(data,day);

    internal static bool Available(Dictionary<string,string> data, int day) => CanIntroduce && SlotOpen(data, day);

    internal static string? Appointment(Dictionary<string,string> data, int day, bool eligible, Meal[]? roster = null, bool preview = false)
    {
        roster ??= Meal.All;
        int pending = Pending(data);
        if (pending > 0 && (!HasVisitor(roster)||EffectiveDay(data,day)==0))
        {
            // Retire only the outstanding invitation. A past visit still blocks a same-day repeat.
            if (!preview) ClearPending(data);
            pending = 0;
        }
        if (!eligible) return null;
        if (pending>0) return pending<day ? Visitor : null;
        // The buyer can still shop on the ordinary cycle without making a promise.
        return day%CabinInterval==0 && HasSponsor(roster) && NoVisitToday(data,day) ? Sponsor : null;
    }

    // Called only after a confirmed native transaction whose item passed the
    // sponsor's fruit and dairy order. One invitation per batch/day, no stacking.
    internal static bool Introduce(Dictionary<string,string> data, int day, bool eligible, string buyer, int score,
        Meal[]? roster = null)
    {
        roster ??= Meal.All;
        if (!eligible || buyer!=Sponsor || score<SampleScore || !HasSponsor(roster) || !HasVisitor(roster) ||
            !SlotOpen(data,day)) return false;
        data[Invited]=day.ToString();
        data[Dated]="1";
        return true;
    }

    // A queued guest may never reach the window. Consume on their native greeting.
    internal static void Visit(Dictionary<string,string> data, int day)
    {
        int invited=EffectiveDay(data,day);
        if (invited>0 && invited<day)
        {
            data[Visited]=day.ToString();
            ClearPending(data);
        }
    }
}
#endif
