#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

// InterruptDialog and FinishConversationNow can execute a line's end action
// before the typewriter reaches its last character. Count only a displayed
// story page. Native advance and all unrelated dialogue actions stay intact.
[HarmonyPatch(typeof(DialogUIManager),"OnCurrentTextDisplayed")]
internal static class StoryDialogue
{
    private static readonly ConditionalWeakTable<Dialogue,Action> pending=new();
    internal static void WhenDisplayed(Dialogue page,Action heard)=>pending.Add(page,heard);

    private static void Prefix(Dialogue? ___currentDialog,Dialogue? ___displayingUncompletedDialog)
    {
        if(___currentDialog!=null&&ReferenceEquals(___currentDialog,___displayingUncompletedDialog)&&
            pending.TryGetValue(___currentDialog,out var heard)&&pending.Remove(___currentDialog))
            heard();
    }
}
#endif
