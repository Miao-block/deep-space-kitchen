#if COOKING_WALL && COOKING_DINER
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// Only the right-hand refusal of a meal gets the tablet's full ink.
// BuildItemRow appends the new row or calls SetAsLastSibling on a cache hit.
[HarmonyPatch(typeof(NegociationUIManager), "BuildItemRow")]
internal static class DinerRefusalContrast
{
    private static void Postfix(GameItem __0, string __1, string __2, NegotiationTabletFrame ___frame)
    {
        if (string.IsNullOrEmpty(__1) || __1 != __2 || __1 == "不感兴趣" ||
            __0 == null || !CookingGameplay.IsDinerProduct(__0) || ItemPinHelper.IsPinned(__0) ||
            !PlayerStore.HasInstance) return;

        var guest = CookingGameplay.AtCounter();
        if (guest == null || !CookingGameplay.Worker(guest) || guest.isBusinessComplete ||
            CookingGameplay.CanServe(guest, __0, out var reason) || reason != __1) return;

        var content = ___frame?.content;
        if (content == null || content.childCount == 0) return;
        var row = content.GetChild(content.childCount - 1);
        string? groupName = row.name switch { "Row" => "Visuals", "SelectedRow" => "Texts", _ => null };
        if (groupName == null || row.Find(groupName) is not RectTransform group ||
            group.Find("Right") is not RectTransform right) return; // Already adjusted or a different layout.
        var fade = group.GetComponent<CanvasGroup>();
        var label = right.GetComponent<TextMeshProUGUI>();
        if (fade == null || !Mathf.Approximately(fade.alpha, .3f) ||
            label == null || label.raycastTarget || label.text != reason) return;

        // The native row and text use top-left anchors. Lift just this text
        // above the disabled group, keeping the tablet's own fades and hover
        // frame. Both the name and separator keep the original group opacity.
        var position = right.anchoredPosition + group.anchoredPosition;
        right.SetParent(row, false);
        right.anchoredPosition = position;
        right.SetSiblingIndex(group.GetSiblingIndex() + 1);
    }
}
#endif
