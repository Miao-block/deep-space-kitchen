#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Independent from Unity's RNG. Camera chatter should never reroll customers.
    private static readonly System.Random voiceRandom = new();
    private static readonly Dictionary<string, Queue<string>> voiceBags = new();
    private static string? voiceLastKey;
    private static GameItem? voiceLastPot;
    private static float voiceLastTime;
    private const float StirRepeatSeconds=20f;
    private static float lastStirGesture;
    private static bool repeatedStir;
    private static string lastCameraLine = "";
    private static PlayerStore? voiceOwner;
    private static int watchNext, smallTalk;
    private static int pendingMorning=-1;

    // The morning report uses the advanced calendar's outer panel, even
    // though the entry point belongs to StartOfDayUIManager. Inner tabs may
    // remain enabled after it closes. Ordinary machine windows are not modal.
    private static bool CameraOverlayBlocking()
    {
        var calendar=AdvCalendarUIManager.Instance;
        if (calendar!=null && calendar.UIPanel!=null && calendar.UIPanel.activeInHierarchy) return true;
        var shop=StoreUIManager.Instance;
        if (shop!=null && ((shop.blackscreen!=null && shop.blackscreen.isActiveAndEnabled) ||
            (shop.backgroundBlocking!=null && shop.backgroundBlocking.activeInHierarchy))) return true;
        var ending=GameOverUIManager.Instance;
        return ending!=null && ending.IsShowing;
    }

    // Close() runs on load and disable. A turn or a visit outside the store
    // only tears down the bubble; neither should restart the owner's rotation.
    private static void ResetCameraSession()
    {
        voiceOwner=cameraPotOwner=null;
        voiceLastKey=null;
        voiceLastPot=null;
        voiceLastTime=0;
        lastStirGesture=0;
        repeatedStir=false;
        voiceBags.Clear();
        lastCameraLine="";
        speechCuts=0;
        watchNext=smallTalk=0;
        pendingMorning=-1;
        cameraSurveyDay=-1;
        nextCameraGlance=nextCameraSurvey=0;
        potWarning=speechWarning=false;
        provisionalPots.Clear();
        CancelCustomerComment();
    }

    // Give the native introduction its first beat. Keep only the actual
    // visitor; a departure, sale or store change must not greet the next one.
#if COOKING_DINER
    private static StoreClient? greetingGuest;
    private static string greetingKey="";
    private static float greetingAt, greetingRequestedAt;
#endif

    private static void CancelCustomerComment()
    {
#if COOKING_DINER
        greetingGuest=null;
        greetingKey="";
#endif
    }

    private static bool NativeDialogueActive()
    {
        var dialogs=DialogUIManager.Instance;
        return dialogs!=null && (
            (dialogs.clientBubble?.typewriter!=null && dialogs.clientBubble.typewriter.isShowingText) ||
            (dialogs.playerBubble?.typewriter!=null && dialogs.playerBubble.typewriter.isShowingText) ||
            (dialogs.currentDialog!=null && !dialogs.IsCurrentDialogEnd()));
    }

    private static bool CameraCanSpeak() =>
        CameraCanSeePots() && root!=null && movingParts.Count==0 && !CameraOverlayBlocking() && !NativeDialogueActive();

    private static bool WarningInProgress() => speechPending.Length!=0 && PotPriority(voiceLastKey)>=160;

    internal static void CameraEvent(string key)
    {
        try { ReceiveCameraEvent(key); }
        catch (Exception error) { WarnPotObserver(error); }
    }

    private static void ReceiveCameraEvent(string key)
    {
        if (!CameraCanSeePots()) return;
        if (key=="night") pendingMorning=-1;
        if (key=="hello")
        {
            // Only a real OpenShutter requests a greeting. Closing a report
            // by itself must not introduce a second one.
            if (CameraOverlayBlocking() || root==null || movingParts.Count!=0)
            {
                pendingMorning=StoreStation.GetDayCounter();
                return;
            }
            pendingMorning=-1;
        }
#if COOKING_DINER
        if (key is "sold" or "usual_paid" or "night") CancelCustomerComment();
        if (key is "lower" or "upper" or "merchant" or "usual_request" or "usual_paid")
        {
            if(CookingGameplay.AtCounter() is not { } guest)return;
            greetingGuest=guest;
            greetingKey=key;
            greetingRequestedAt=Time.unscaledTime;
            greetingAt=Time.unscaledTime+.65f;
            return;
        }
#endif
        TryCameraEvent(key,null);
    }

    private static bool ResumeMorning()
    {
        if (pendingMorning<0) return false;
        if (!CameraCanSeePots() || StoreStation.GetDayCounter()!=pendingMorning)
        {
            pendingMorning=-1;
            return false;
        }
        if (!CameraCanSpeak() || WarningInProgress()) return false;
        pendingMorning=-1;
        return TryCameraEvent("hello",null);
    }

    private static void UpdateCustomerComment()
    {
#if COOKING_DINER
        if (greetingGuest==null) return;
        float now=Time.unscaledTime;
        if (now>greetingRequestedAt+25f || !CameraCanSeePots() ||
            !ReferenceEquals(greetingGuest,CookingGameplay.AtCounter()))
        {
            CancelCustomerComment();
            return;
        }
        if (NativeDialogueActive())
        {
            greetingAt=now+.45f;
            return;
        }
        if (now<greetingAt || root==null || movingParts.Count!=0 || CameraOverlayBlocking() || WarningInProgress()) return;
        string key=greetingKey;
        CancelCustomerComment();
        // The native greeting hook already deduplicates by StoreClient.
        // A different visitor of the same type is not a repeated utensil action.
        TryCameraEvent(key,null,distinctGuest:true);
#endif
    }

    private static bool TryAnnouncePot(string key,GameItem pot)
    {
        if (!CameraCanSpeak())
        {
            nextCameraSurvey=0;
            return false;
        }
        if (PotPriority(key)<160 && (pendingMorning>=0 || (speechPending.Length!=0 && voiceLastKey=="hello")))
        {
            // Off-stove reminders normally poll every 15 seconds. Recheck
            // the pot soon after a greeting rather than queuing stale text.
            nextCameraSurvey=Math.Min(nextCameraSurvey,Time.unscaledTime+1.5f);
            return false;
        }
        // Background reminders can wait until the current sentence ends.
        // Escalating heat and liquid warnings can still interrupt it.
        if (speechPending.Length!=0 && (PotPriority(key)<160 || PotPriority(key)<=PotPriority(voiceLastKey)))
            return false;
        return TryCameraEvent(key,pot,requireVisible:true);
    }

    private static bool TryCameraEvent(string key, GameItem? pot, bool requireVisible=false, bool distinctGuest=false)
    {
        // No shuffling, cooldowns or deferred ordinary actions during a conversation.
        // A native hook may run in the middle of a successful cooking or sales callback.
        try
        {
            if (!CameraCanSpeak() || (WarningInProgress() && PotPriority(key)<=PotPriority(voiceLastKey))) return false;
            return StartCameraLine(key,pot,requireVisible,distinctGuest);
        }
        catch (Exception error) { WarnPotObserver(error); return false; }
    }

    private static bool StartCameraLine(string key, GameItem? pot, bool requireVisible, bool distinctGuest)
    {
        if (!ReferenceEquals(voiceOwner,owner))
        {
            voiceLastKey=null;
            voiceLastPot=null;
            voiceBags.Clear();
            lastCameraLine="";
            voiceOwner=owner;
        }
        string group=requireVisible && pot!=null ? PotLineGroup(key,pot) : key;
        if (!CameraCustomers.TryGetValue(group,out var lines) &&
            !CameraFood.TryGetValue(group,out lines) &&
            !CameraCook.TryGetValue(group,out lines) &&
            !CameraEquipment.TryGetValue(group,out lines) &&
            !CameraDrinks.TryGetValue(group,out lines)) return false;
        if (lines.Length==0) return false;
        float now=Time.unscaledTime;
        // Alternating between two pans used to produce a line on every stir.
        // Keep the first two reactions (including an immediate pan switch).
        // Continued stirring shares a clock across burners in this direction.
        // A skipped gesture keeps the streak alive, but never moves the next
        // allowed remark, draws a line, or interrupts the active bubble.
        bool stirring=pot!=null && (key is "stir" or "reverse");
        bool continuing=stirring && voiceLastPot!=null && voiceLastKey==key &&
            now-lastStirGesture<StirRepeatSeconds;
        if (stirring) lastStirGesture=now;
        if (continuing && repeatedStir && now-voiceLastTime<StirRepeatSeconds) return false;
        if (!distinctGuest && voiceLastKey==key && ReferenceEquals(voiceLastPot,pot) && now-voiceLastTime<4f) return false;
        if (!voiceBags.TryGetValue(group,out var choices) || choices.Count==0)
        {
            string[] order=(string[])lines.Clone();
            for(int i=order.Length-1;i>0;i--)
            {
                int j=voiceRandom.Next(i+1);
                (order[i],order[j])=(order[j],order[i]);
            }
            if(order.Length>1 && order[0]==lastCameraLine)
                (order[0],order[1])=(order[1],order[0]);
            voiceBags[group]=choices=new Queue<string>(order);
        }
        var selected=choices.Peek();
        // A new player action during a turn supersedes the held greeting.
        // Passive safety notices may finish first without canceling it.
        if (!requireVisible) pendingMorning=-1;
        SpeakCamera(selected,group,Array.IndexOf(lines,selected)+1);
        if (speechPending.Length==0) return false;
        if (speechUntil<=0 || speechPanel==null || !speechPanel.gameObject.activeSelf)
        {
            // Pending text alone does not mean the player saw a reminder.
            // Leave the entry in the bag and do not write the pot marker.
            // The next survey will re-evaluate the current pot, so never
            // replay a stale warning after a missing font or UI is restored.
            DiscardCameraLine(true);
            return false;
        }
        lastCameraLine=choices.Dequeue();
        voiceLastKey=key;
        voiceLastPot=pot;
        voiceLastTime=now;
        repeatedStir=continuing;
        return true;
    }
}
#endif
