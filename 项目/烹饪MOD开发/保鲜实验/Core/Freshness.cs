using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProbablyStolenCooking.Preservation;

public enum Storage { Ambient, Chilled, Frozen }
public enum StackVote { Native, Block, RequireNativeApproval }
public enum RestoreStatus { Restored, Migrated, Unmanaged, Invalid }

public sealed class Rules
{
    public const string Mod = "cooking_wok_prototype";
    public const string Tag = Mod + ".freshness";
    public const string Plate = "cooking_plated_food", Pack = "cooking_packaged_food";
    public const string Waste = "cooking_rotten_mass"; // proposed ID, not a registered factory
    public const int UnitsPerNight = 4;
    public int ChilledCost { get; }
    public int FrozenCost { get; }
    public int DishNights { get; }
    private readonly Dictionary<string,int> nights = new(StringComparer.Ordinal)
    {
        ["cooking_starch_root"]=5, ["cooking_sugar_pod"]=4, ["cooking_hot_grain"]=8,
        ["cooking_snack_bean"]=7, ["cooking_meat_fungus"]=3, ["cooking_meat_brick"]=4,
        ["cooking_fat_paste"]=5, ["cooking_blood_tofu"]=2, ["cooking_fish_offal"]=1,
        ["cooking_rat_offal"]=1, ["cooking_acid_grass"]=4, ["cooking_fermented_solids"]=3,
        ["cooking_space_yogurt"]=2, ["cooking_pectin_jam"]=6
    };

    public Rules(int chilledCost=2, int frozenCost=0, int dishNights=2,
        IReadOnlyDictionary<string,int>? overrides=null)
    {
        if (frozenCost<0 || chilledCost<frozenCost || chilledCost>UnitsPerNight)
            throw new ArgumentException("Expected 0 <= frozen <= chilled <= 4");
        ChilledCost=chilledCost; FrozenCost=frozenCost; DishNights=Validate(dishNights);
        if (overrides!=null)
            foreach(var pair in overrides)
            {
                if (!nights.ContainsKey(pair.Key)) throw new ArgumentException("Unknown pantry ID");
                nights[pair.Key]=Validate(pair.Value);
            }
    }
    private static int Validate(int n) => n>0 && n<=3650 ? n : throw new ArgumentOutOfRangeException(nameof(n));
    internal int Cost(Storage mode) => mode switch
    {
        Storage.Ambient=>UnitsPerNight, Storage.Chilled=>ChilledCost, Storage.Frozen=>FrozenCost,
        _=>throw new ArgumentOutOfRangeException(nameof(mode))
    };

    // The host must verify the source and exclude protected items before passing them in.
    public bool Managed(string source, string id, bool protectedItem=false) =>
        source==Mod && !protectedItem && (nights.ContainsKey(id) || id==Plate || id==Pack);
    public bool Raw(string id) => nights.ContainsKey(id);
    public Stamp NewRaw(string id, int day) => new Stamp(id,day,-1,day,nights[id]*UnitsPerNight,0,0,false,false);
    public Stamp Cook(string outputId, int day, params Stamp[] inputs)
    {
        if ((outputId!=Plate && outputId!=Pack) || inputs==null || inputs.Length==0)
            throw new ArgumentException("A dish needs a supported output and at least one tracked input");
        int origin=day, made=day, remaining=DishNights*UnitsPerNight, frozen=0, cold=0;
        bool legacy=false, reworked=false;
        foreach(var s in inputs)
        {
            if (s==null || s.Day!=day || s.Rotten || !Managed(Mod,s.Id))
                throw new InvalidOperationException("Missing, stale or spoiled ingredient state");
            origin=Math.Min(origin,s.Origin);
            if (s.Made>=0) { made=Math.Min(made,s.Made); reworked=true; }
            remaining=Math.Min(remaining,s.Remaining);
            frozen=Math.Max(frozen,s.Freezes);
            cold=Math.Max(cold,s.ColdNights);
            legacy|=s.Legacy;
        }
        return new Stamp(outputId,origin,made,day,remaining,frozen,cold,false,legacy,reworked);
    }

    // Null means the tag was absent. An empty/corrupt/future tag may never create fresh food.
    public RestoreStatus Restore(string source,string id,bool protectedItem,int today,string? data,
        int? oldMadeDay,out Stamp? value,bool migratingLegacySave=false)
    {
        value=null;
        if(!Managed(source,id,protectedItem)) return RestoreStatus.Unmanaged;
        if(today<0) return RestoreStatus.Invalid;
        bool raw=Raw(id);
        if(data==null)
        {
            if(!migratingLegacySave || oldMadeDay<0 || oldMadeDay>today || (raw && oldMadeDay.HasValue))
                return RestoreStatus.Invalid;
            int first=oldMadeDay??today;
            int budget=raw ? nights[id]*UnitsPerNight : DishNights*UnitsPerNight;
            int left=(int)Math.Max(0L,budget-(today-(long)first)*UnitsPerNight);
            value=new Stamp(id,first,raw?-1:first,today,left,0,0,false,true);
            return RestoreStatus.Migrated;
        }
        var p=data.Split('|');
        if(p.Length!=11 || p[0]!="1" || p[1]!=id) return RestoreStatus.Invalid;
        var a=new int[9];
        for(int i=0;i<a.Length;i++)
            if(!int.TryParse(p[i+2],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out a[i]))
                return RestoreStatus.Invalid;
        if((oldMadeDay.HasValue && oldMadeDay.Value!=a[1]) || a[2]>today || raw!=(a[1]==-1) || a[6]<0 || a[6]>1 || a[7]<0 || a[7]>1 || a[8]<0 || a[8]>1 || (raw && a[8]!=0))
            return RestoreStatus.Invalid;
        try
        {
            value=new Stamp(id,a[0],a[1],a[2],a[3],a[4],a[5],a[6]==1,a[7]==1,a[8]==1);
            return RestoreStatus.Restored;
        }
        catch(ArgumentException) {return RestoreStatus.Invalid;}
    }

    // Raw food only. A match is a veto filter, never permission to bypass native checks.
    public StackVote Stack(bool leftManaged,bool rightManaged,Stamp? a,Stamp? b,string? leftKey,string? rightKey)
    {
        if(!leftManaged && !rightManaged) return StackVote.Native;
        if(!leftManaged || !rightManaged || a==null || b==null || !Raw(a.Id) || a.Rotten ||
           string.IsNullOrEmpty(leftKey) || leftKey!=rightKey || a.Encode()!=b.Encode())
            return StackVote.Block;
        return StackVote.RequireNativeApproval;
    }
}

// Immutable, one value per homogeneous lot. Never attached to vanilla food.
public sealed class Stamp
{
    public string Id {get;}
    public int Origin {get;}
    public int Made {get;} // -1 until first cooking
    public int Day {get;}
    public int Remaining {get;}
    public int Freezes {get;}
    public int ColdNights {get;}
    public bool WasFrozen {get;}
    public bool Legacy {get;}
    public bool Reworked {get;}
    public bool Rotten => Remaining==0;
    public string VisibleId => Rotten ? Rules.Waste : Id;
    public bool EligibleAsNew => !Legacy && !Reworked && !Rotten && Made==Day && Origin==Day && ColdNights==0;
    internal Stamp(string id,int origin,int made,int day,int remaining,int freezes,int cold,bool wasFrozen,bool legacy,bool reworked=false)
    {
        if(origin<0 || day<origin || (made!=-1 && (made<origin || made>day)) || remaining<0 ||
           remaining>3650*Rules.UnitsPerNight || freezes<0 || cold<freezes || cold>day-origin ||
           (wasFrozen && (freezes==0 || remaining==0))) throw new ArgumentException("Invalid freshness state");
        Id=id; Origin=origin; Made=made; Day=day; Remaining=remaining;
        Freezes=freezes; ColdNights=cold; WasFrozen=wasFrozen; Legacy=legacy; Reworked=reworked;
    }
    public string Encode()=>FormattableString.Invariant($"1|{Id}|{Origin}|{Made}|{Day}|{Remaining}|{Freezes}|{ColdNights}|{(WasFrozen?1:0)}|{(Legacy?1:0)}|{(Reworked?1:0)}");
    public long? ExpiresOn(Rules rules,Storage mode)
    {
        if(Rotten) return Day;
        int cost=rules.Cost(mode);
        return cost==0 ? null : (long)Day+(Remaining+cost-1)/cost;
    }
    public Stamp Overnight(Rules rules,int nextDay,Storage mode,bool powered)
    {
        if(nextDay<Day) throw new ArgumentOutOfRangeException(nameof(nextDay));
        if(nextDay==Day || Rotten) return this;
        if(nextDay-Day!=1) throw new InvalidOperationException("Replay each missing night separately");
        var effective=powered ? mode : Storage.Ambient;
        int left=Math.Max(0,Remaining-rules.Cost(effective));
        bool frozen=effective==Storage.Frozen;
        return new Stamp(Id,Origin,Made,nextDay,left,Freezes+(frozen&&!WasFrozen?1:0),
            ColdNights+(effective==Storage.Ambient?0:1),frozen && left>0,Legacy,Reworked);
    }
    public Stamp Thaw() => WasFrozen
        ? new Stamp(Id,Origin,Made,Day,Remaining,Freezes,ColdNights,false,Legacy,Reworked) : this;
    public Stamp Reheat()
    {
        if(Rotten || Made<0) throw new InvalidOperationException("Not a usable dish");
        return new Stamp(Id,Origin,Made,Day,Remaining,Freezes,ColdNights,false,Legacy,true);
    }
    public Stamp Portion(string id)
    {
        if(Rotten || (id!=Id && (Made<0 || (id!=Rules.Plate && id!=Rules.Pack))))
            throw new InvalidOperationException("Invalid portion");
        return new Stamp(id,Origin,Made,Day,Remaining,Freezes,ColdNights,WasFrozen,Legacy,Reworked);
    }
}
