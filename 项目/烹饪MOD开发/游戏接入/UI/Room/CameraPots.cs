#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // The small, optional record travels with this GameItem. Replacing the Pan
    // during a staged action, swapping burners or loading a save cannot attach
    // a previous occupant's history to the new pot. Never edit PanState here.
    private const string CameraPotKey = ModEntry.Id + ".camera.pot.v1";
    private static readonly int[] PotRestDays = { 100, 50, 20, 10, 5, 3 };
    private static int cameraSurveyDay = -1;
    private static float nextCameraSurvey, nextCameraGlance;
    private static PlayerStore? cameraPotOwner;
    private static bool potWarning;

    // Save the normal marker immediately, but make its first few glyphs
    // interruptible. No text queue: on interruption the next glance must
    // re-evaluate the *actual* pot, not replay a stale line.
    private const float PotReadSeconds=.6f;
    private static readonly List<(GameItem Pot,string Before,string After)> provisionalPots=new();

    private static void InterruptPotComment(bool obscured=false)
    {
        if (provisionalPots.Count==0) return;
        try
        {
            if (!CameraCanSeePots() || (!obscured && Time.unscaledTime-speechRequestedAt>=PotReadSeconds)) return;
            foreach(var entry in provisionalPots)
                if (entry.Pot!=null && GeneralHelper.IsItemEffectivelyOwned(entry.Pot) &&
                    entry.Pot.ReadTagString(CameraPotKey)==entry.After)
                    entry.Pot.ModifyTag(CameraPotKey,t=>t.Enable().SetString(entry.Before),false);
            nextCameraSurvey=0;
            if (obscured) nextCameraGlance=0;
        }
        catch(Exception error){ WarnPotObserver(error); }
        finally { provisionalPots.Clear(); }
    }

    private static string PotLineGroup(string key,GameItem pot)
    {
        if (key is "burn" or "dry" && CookingGameplay.TryGetPan(pot,out var pan) &&
            (pan.Heat==HeatLevel.Off || !pan.IsOnStove))
            return "cold_"+key;
        if (key.StartsWith("rest",StringComparison.Ordinal) &&
            int.TryParse(pot.ReadTagString(CameraPotKey)?.Split('/')[0],out var stamp) &&
            StoreStation.GetDayCounter()-stamp>PotPriority(key))
            return "rest_late";
        return key;
    }

    [Flags]
    private enum PotView { None=0, Water=1, Broth=2, Base=4, Scorched=8, Carbon=16, Blackened=32, Hot=64, Solids=128 }

    private static bool CameraCanSeePots() =>
        ready && !failed && wall.Has(Fixture.Camera) && PlayerStore.HasInstance &&
        ReferenceEquals(owner, PlayerStore.Instance) && owner!.playerLocation==PlayerStore.PlayerLocation.IN_STORE &&
        !ChemicalHelper.IsNightSimulationRunning;

    internal static void CameraTouched(GameItem wok)
    {
        if (!CameraCanSeePots()) return;
        try
        {
            int day = StoreStation.GetDayCounter();
            if (day<0) return;
            provisionalPots.RemoveAll(x=>ReferenceEquals(wok,x.Pot));
            ObservePot(wok,day,true);
            if (ReferenceEquals(wok,voiceLastPot) && voiceLastKey?.StartsWith("rest",StringComparison.Ordinal)==true &&
                speechPending.Length!=0)
            {
                // Silent actions (heat, lid, ladle, successful unmount) also
                // invalidate a reminder that this very pot is standing idle.
                InterruptPotComment();
                speechPending="";
                voiceLastPot=null;
                voiceLastKey=null;
                if (speechPanel!=null) speechPanel.gameObject.SetActive(false);
            }
        }
        catch (Exception error) { WarnPotObserver(error); }
    }

    private static void WarnPotObserver(Exception error)
    {
        if (!potWarning) Debug.LogWarning("[COOKING_CAMERA] pot observer: "+error.Message);
        potWarning=true;
    }

    private static void WatchCameraPots()
    {
        if (!CameraCanSeePots()) return;
        try
        {
            if (CameraOverlayBlocking() || root==null || movingParts.Count!=0 || NativeDialogueActive())
            {
                nextCameraGlance=nextCameraSurvey=0;
                return;
            }
            float now=Time.unscaledTime;
            if (!ReferenceEquals(cameraPotOwner,owner))
            {
                cameraPotOwner=owner;
                cameraSurveyDay=-1;
                nextCameraGlance=nextCameraSurvey=0;
                potWarning=false;
            }
            if (now<nextCameraGlance) return;
            nextCameraGlance=now+0.7f;
            int day=StoreStation.GetDayCounter();
            if (day<0) return;
            var left=Wok(0);
            var right=Wok(1);
            string? chosen=null;
            GameItem? speaker=null;
            List<GameItem>? sameEvent=null;
            void Inspect(GameItem? item)
            {
                if (item==null) return;
                string? key=ObservePot(item,day,false);
                if (key==null) return;
                if (PotPriority(key)>PotPriority(chosen))
                {
                    chosen=key;
                    speaker=item;
                    sameEvent=null;
                }
                // Two pans may have reached "dry" together, but only one
                // still has its burner on. Acknowledge the same wording only.
                else if (key==chosen && speaker!=null && PotLineGroup(key,item)==PotLineGroup(key,speaker))
                    (sameEvent??=new()).Add(item);
            }
            Inspect(left);
            if (!ReferenceEquals(left,right)) Inspect(right);
            // Survey retail/storage stock sparingly. Mounted cookware is always
            // read above; a newly purchased pot also registers at its first use.
            if (day!=cameraSurveyDay || now>=nextCameraSurvey)
            {
                cameraSurveyDay=day;
                nextCameraSurvey=now+15;
                foreach (var item in CookingGameplay.AvailableWoks())
                    if (!ReferenceEquals(item,left) && !ReferenceEquals(item,right)) Inspect(item);
            }
            // Only acknowledge what was announced. Lower-priority pots retain
            // their old baseline and are re-evaluated, not played from a queue.
            if (chosen!=null && speaker!=null && TryAnnouncePot(chosen,speaker))
            {
                ObservePot(speaker,day,false,true);
                if (sameEvent!=null)
                    foreach (var item in sameEvent) ObservePot(item,day,false,true);
            }
        }
        catch (Exception error) { WarnPotObserver(error); }
    }

    private static int PotPriority(string? key) => key switch
    {
        null=>0, "char"=>200, "dry"=>170, "burn"=>160, "soup"=>150,
        _=>key.StartsWith("rest",StringComparison.Ordinal) && int.TryParse(key.Substring(4),out int days)?days:0
    };

    private static PotView PotStatus(Pan pan)
    {
        var view=PotView.None;
        // Native solids stay behind even after the last evaporatable water
        // has gone. Match the cooking model's FreeWater test for dry warnings.
        if (pan.WaterMicroliters>pan.NativeSolutes.Values.Sum()) view|=PotView.Water;
        if (pan.HasBroth) view|=PotView.Broth;
        if (pan.Heat!=HeatLevel.Off && pan.IsOnStove || pan.BodyTemperatureCelsius>=100) view|=PotView.Hot;
        if (pan.OilMicroliters>0 && pan.OilTemperatureCelsius>=195) view|=PotView.Scorched;
        foreach (var ingredient in pan.Ingredients)
        {
            view|=PotView.Solids;
            if (ingredient.Name=="汤底" && ingredient.TagAmounts.ContainsKey("高汤")) view|=PotView.Base;
            if (ingredient.CharcoalReady) view|=PotView.Carbon;
            if (ingredient.Thermal.Charring>=100) view|=PotView.Blackened;
            if (ingredient.Thermal.Charring>=20 && ingredient.Thermal.TemperatureCelsius>=120)
                view|=PotView.Scorched;
        }
        return view;
    }

    private static string? ObservePot(GameItem wok,int day,bool touched,bool acknowledge=false)
    {
        if (!GeneralHelper.IsItemEffectivelyOwned(wok) || !CookingGameplay.TryGetPan(wok,out var pan)) return null;
        var current=PotStatus(pan);
        string raw=wok.ReadTagString(CameraPotKey) ?? "";
        int last=day, announced=0;
        string? line=null;
        // A legacy pot or an unreadable observation starts today. Do not
        // retrospectively announce burnt food the player just bought.
        if (!touched && raw.Length!=0 && raw.Split('/') is {Length:3} parts &&
            int.TryParse(parts[0],out int stamp) && stamp>=0 && stamp<=day &&
            int.TryParse(parts[1],out int milestone) && milestone>=0 && milestone<=day-stamp &&
            byte.TryParse(parts[2],out byte bits))
        {
            last=stamp;
            announced=milestone;
            var prior=(PotView)bits;
            var added=current & ~prior;
            if ((added&PotView.Carbon)!=0) line="char";
            else if ((added&PotView.Base)!=0 ||
                ((prior&PotView.Water)!=0 && (current&PotView.Water)==0 && ((prior|current)&PotView.Hot)!=0))
                line="dry";
            else if ((added&PotView.Scorched)!=0 ||
                ((added&PotView.Blackened)!=0 && (prior&PotView.Scorched)==0))
                line="burn";
            else if ((added&PotView.Broth)!=0 ||
                ((current&(PotView.Broth|PotView.Solids))==PotView.Broth && (prior&PotView.Solids)!=0))
                line="soup";
            else foreach(int days in PotRestDays)
            {
                if (day-last<days || announced>=days) continue;
                announced=days;
                line="rest"+days;
                break;
            }
            if (last==stamp && announced==milestone && current==prior) return null;
        }
        if (line!=null && !acknowledge) return line;
        string update=$"{last}/{announced}/{(int)current}";
        if (raw!=update)
        {
            wok.ModifyTag(CameraPotKey,t=>t.Enable().SetString(update),false);
            if (acknowledge) provisionalPots.Add((wok,raw,update));
        }
        return line;
    }
}
#endif
