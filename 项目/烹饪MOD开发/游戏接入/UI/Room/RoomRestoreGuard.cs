using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProbablyStolenCooking.Integration;

internal static class RoomBays
{
    // Keep the native inventory enumeration order. Installed is a separate flag word.
    internal const string Installed = "installed", Bench = "bench", Rack = "rack", Rail = "hood_rail",
        Cold = "fridge", Waste = "waste", Pass = "pass", Pickup = "core_pickup",
        FirstMount = "mount0", SecondMount = "mount1";
    // New shelves are appended. Never renumber an old bay or save unused pages.
    internal static readonly string[] StoreShelves=Enumerable.Range(1,14).Select(i=>"market_shelf_"+i).ToArray();
    internal static bool IsStoreShelf(string name)=>name.StartsWith("market_shelf_",StringComparison.Ordinal)
        && Array.IndexOf(StoreShelves,name)>=0;
    internal static readonly IReadOnlyList<string> Names = Array.AsReadOnly(new[]
        { Bench, Rack, Rail, Cold, Waste, Pass, Pickup, FirstMount, SecondMount }.Concat(StoreShelves).ToArray());
}

// Retain the original strings. Re-serializing an unknown mod's data through
// a different serializer could erase fields or change its numeric representation.
internal sealed class RoomRestoreGuard<T>
{
    private readonly Dictionary<string,string?> source = new();
    private readonly Dictionary<string,Dictionary<int,(string Name,int Count)>> expected = new();
    private readonly HashSet<int> ids = new();
    private readonly List<T> savedFeatures = new();
    private readonly Func<T,int> parent;
    internal RoomRestoreGuard(Func<T,int> parentId) => parent = parentId;

    private static void Remember(IDictionary<string,string> data,string prefix,Dictionary<string,string?> before)
    {
        // A missing pickup key is meaningful. Preserve the absence of any other
        // key too, even if an encoder touched it before throwing.
        void Save(string suffix)
        {
            string key = prefix + suffix;
            before[key] = data.TryGetValue(key,out var raw) ? raw : null;
        }
        Save(RoomBays.Installed);
        foreach (var suffix in RoomBays.Names) Save(suffix);
    }

    private static void Restore(IDictionary<string,string> data,Dictionary<string,string?> before)
    {
        foreach (var entry in before)
        {
            if (entry.Value == null) data.Remove(entry.Key);
            else data[entry.Key] = entry.Value;
        }
    }

    internal void Capture(IDictionary<string,string> data,string prefix,IEnumerable<T> features,
        Func<string,bool,bool> available)
    {
        source.Clear();
        expected.Clear();
        ids.Clear();
        savedFeatures.Clear();
        Remember(data,prefix,source);
        var problems = new List<string>();
        foreach (var suffix in RoomBays.Names)
        {
            string key = prefix + suffix;
            if (source[key] is not { } raw) continue;
            try { Read(key,raw,problems,available); }
            catch (Exception error)
            {
                // A truncated room still owns the feature records of its complete
                // item IDs. Never load the truncated object or rewrite its bytes.
                RememberReadableIds(raw);
                problems.Add(key+" "+error.Message);
            }
        }
        savedFeatures.AddRange(features.Where(f=>ids.Contains(parent(f))));
        if (problems.Count!=0) throw new InvalidOperationException(string.Join("; ",problems));
    }

    private void RememberReadableIds(string raw)
    {
        using var reader = new JsonTextReader(new System.IO.StringReader(raw)) { DateParseHandling = DateParseHandling.None };
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.Integer || reader.Depth != 3 ||
                    reader.Value is not long id || id < int.MinValue || id > int.MaxValue) continue;
                var path = reader.Path;
                if (path.StartsWith("saveItems[",StringComparison.Ordinal) &&
                    path.EndsWith("].uniqueId",StringComparison.Ordinal)) ids.Add((int)id);
            }
        }
        catch (JsonReaderException) { /* Only retain IDs read before the malformed token. */ }
    }

    internal bool HasKitchenContents(string prefix, string stoveId)
    {
        // Older builds wrote an unused K01 even for an untouched ordinary shop.
        foreach (var bay in expected)
            if (bay.Value.Count != 0 && !(bay.Key == prefix + RoomBays.FirstMount &&
                bay.Value.Count == 1 && bay.Value.Values.Single() == (stoveId,1))) return true;
        return false;
    }

    internal bool HasSavedFeatures => savedFeatures.Count != 0;

    internal void ExcludeRestoredItems(IEnumerable<int> restored)
    {
        // Do not overwrite newer inventory state when a corrupt blob also names
        // an item successfully attached to the player's native inventory.
        ids.ExceptWith(restored);
        savedFeatures.RemoveAll(f => !ids.Contains(parent(f)));
    }

    private void Read(string key,string raw,List<string> problems,Func<string,bool,bool>? available)
    {
        var contents=expected[key]=new();
        var nodes=JObject.Parse(raw)["saveItems"] as JArray ?? throw new InvalidOperationException("Missing saveItems in "+key);
        int bags=0;
        foreach (var node in nodes)
        {
            var name=(string?)node["identifier"];
            if (name=="save_bag") { bags++; continue; }
            if (node["uniqueId"]?.Type!=JTokenType.Integer) { problems.Add(key+" missing item ID"); continue; }
            int id=(int)node["uniqueId"]!;
            if (!ids.Add(id)) problems.Add(key+" duplicate item ID "+id);
            if (string.IsNullOrEmpty(name)) { problems.Add(key+" missing identifier"); continue; }
            if (node["unitCount"]?.Type!=JTokenType.Integer) { problems.Add(key+" missing count "+id); continue; }
            contents[id]=(name,(int)node["unitCount"]!);
            if (available!=null && !available(name,(string?)node["itemType"]=="GameCharacterItem"))
                problems.Add(key+" unavailable item "+name);
        }
        if (bags!=1) problems.Add(key+" invalid carrier count "+bags);
    }

    internal void Verify(string key,IEnumerable<(int Id,string Name,int Count)> actual)
    {
        if (!expected.TryGetValue(key, out var wanted)) return;
        var seen = new HashSet<int>();
        foreach (var item in actual)
            if (!seen.Add(item.Id) || !wanted.TryGetValue(item.Id,out var before) || before!=(item.Name,item.Count))
                throw new InvalidOperationException($"Unexpected kitchen item {item.Id} in {key}");
        if (seen.Count!=wanted.Count) throw new InvalidOperationException("Missing kitchen contents in "+key);
    }

    internal void Preserve(IDictionary<string,string> data,List<T> features)
    {
        Restore(data,source);
        // Include all features of each protected item, even when an earlier
        // failed save attempt has already appended part of that item's list.
        features.RemoveAll(f=>ids.Contains(parent(f)));
        features.AddRange(savedFeatures);
    }

    // Native SaveManager.EncodeNode appends to the live feature list. Roll that
    // list back together with the original blobs on either encode or write failure.
    internal static void Write(IDictionary<string,string> data,string prefix,List<T> features,
        Func<T,int> parentId,Func<string,IEnumerable<(int Id,string Name,int Count)>> collect,
        Func<string,string?> encode)
    {
        var before = new Dictionary<string,string?>();
        Remember(data,prefix,before);
        var originalFeatures = features.ToArray();
        var inventory = new Dictionary<string,(int Id,string Name,int Count)[]>();
        var current = new HashSet<int>();
        foreach (var suffix in RoomBays.Names)
        {
            var items = inventory[suffix] = collect(suffix).ToArray();
            foreach (var item in items)
                if (!current.Add(item.Id))
                    throw new InvalidOperationException($"Duplicate kitchen item {item.Id} in {suffix}");
        }
        try
        {
            features.RemoveAll(f=>current.Contains(parentId(f)));
            var staged = new Dictionary<string,string?>();
            var guard = new RoomRestoreGuard<T>(parentId);
            var problems = new List<string>();
            foreach (var suffix in RoomBays.Names)
            {
                string key = prefix + suffix;
                var raw = staged[key] = encode(suffix);
                var items = inventory[suffix];
                // Encoders may omit an empty shelf. A supplied carrier, even
                // if empty, still has to pass the same ID and count checks.
                if(RoomBays.IsStoreShelf(suffix) && items.Length==0 && raw==null)continue;
                if (suffix==RoomBays.Pickup && items.Length==0)
                {
                    if (raw!=null) throw new InvalidOperationException("Empty optional bay must have no save key: "+key);
                    continue;
                }
                if (raw==null) throw new InvalidOperationException("Missing encoded kitchen data in "+key);
                guard.Read(key,raw,problems,null);
                if (problems.Count!=0) throw new InvalidOperationException(string.Join("; ",problems));
                guard.Verify(key,items);
            }
            foreach (var entry in staged)
            {
                if (entry.Value==null) data.Remove(entry.Key);
                else data[entry.Key]=entry.Value;
            }
        }
        catch
        {
            features.Clear();
            features.AddRange(originalFeatures);
            Restore(data,before);
            throw;
        }
    }
}
