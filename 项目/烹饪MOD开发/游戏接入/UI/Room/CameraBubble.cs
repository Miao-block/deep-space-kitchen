#if COOKING_WALL
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Borrow the game's dialogue artwork and current language font. No dialogue,
    // click-advance component, customer callback or typewriter is ever cloned.
    private static RectTransform? speechPanel;
    private static TextMeshProUGUI? speechText;
    private static string speechPending = "";
    private static float speechStart, speechUntil, speechRequestedAt, speechLastTickAt;
    private static int speechRevealed;
    private static bool speechWarning;
    private static float retrySpeechFontAt;
    private static string? reportedSpeechFont;
    private static string speechGroup="";
    private static int speechRow,speechCuts,nextClickRow;
    private static bool speechLogged;
    private static readonly Vector3[] speechCorners=new Vector3[4];
    private static readonly Vector3[] nativeBubbleCorners=new Vector3[4];

    private static void SpeakCamera(string line,string? group=null,int row=1)
    {
        // Clicks and the camera gift enter here directly, outside TryCameraEvent.
        if (string.IsNullOrWhiteSpace(line) || (group==null && (!CameraCanSpeak() || WarningInProgress())))
        {
            nextClickRow=0;
            return;
        }
        // A new event cancels both the current reveal and all unread pages.
        InterruptPotComment(!speechLogged);
        if (speechPending.Length>0 && speechLogged) speechCuts++;
        speechLogged=false;
        speechGroup=group ?? (nextClickRow>0?"click":"gift");
        speechRow=group==null && nextClickRow>0 ? nextClickRow : row;
        nextClickRow=0;
        speechPending = line.Trim();
        voiceLastKey = null;
        voiceLastPot = null;
        speechRequestedAt = speechStart = Time.unscaledTime;
        speechRevealed = 0;
        speechUntil = retrySpeechFontAt = 0;
        // Do not recursively start a due greeting before the caller has
        // committed this gesture's priority and the pot observation.
        UpdateCameraSpeech(immediate:true);
    }

    private static void CloseCameraSpeech()
    {
        CancelCustomerComment();
        // A native transition may hide the whole shop between our poll
        // and the first TMP render. Tick then calls Leave() directly.
        bool obscured=ready && !failed && !speechLogged && speechPending.Length!=0 && CameraOverlayBlocking();
        if (obscured && speechGroup=="hello" && CameraCanSeePots())
            pendingMorning=StoreStation.GetDayCounter();
        DiscardCameraLine(!speechLogged);
        reportedSpeechFont = null;
        if (speechPanel != null)
        {
            speechPanel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(speechPanel.gameObject);
        }
        speechPanel = null;
        speechText = null;
    }

    // A native introduction may interrupt an unrelated sentence. Retain the pending
    // one-shot greeting and its original guest, never the interrupted text.
    private static void DiscardCameraLine(bool obscured)
    {
        InterruptPotComment(obscured);
        if (speechLogged && speechPending.Length!=0) speechCuts++;
        speechPending="";
        speechLogged=false;
        nextClickRow=speechRevealed=0;
        voiceLastKey=null;
        voiceLastPot=null;
        speechUntil=retrySpeechFontAt=0;
        if (speechPanel!=null && speechPanel.gameObject.activeSelf) speechPanel.gameObject.SetActive(false);
    }

    // Before the first customer, clientBubble can still point at the LCD prefab.
    // Measuring TMP text already requests glyphs, so check the whole utterance
    // before either GetPreferredValues or setting text, including on panel reuse.
    private static TMP_FontAsset? ChooseSpeechFont(TMP_FontAsset? dialogFont)
    {
        bool Covers(TMP_FontAsset? candidate)
        {
            if (candidate == null || candidate.material == null) return false;
            foreach (char c in speechPending)
            {
                if (c == '\r' || c == '\n') continue;
                if (!candidate.HasCharacter(c, searchFallbacks:true, tryAddCharacter:true)) return false;
            }
            return true;
        }
        var fonts = FontLoader.Instance;
        if (fonts != null && Covers(fonts.simplifiedChineseFont)) return fonts.simplifiedChineseFont;
        if (Covers(dialogFont)) return dialogFont;
        if (Covers(font)) return font;
        if (fonts != null && Covers(fonts.simplifiedChineseHandwrittenFont)) return fonts.simplifiedChineseHandwrittenFont;
        return null;
    }

    private static bool PrepareCameraSpeech()
    {
        bool reuse = speechPanel != null && speechPanel.parent == root && speechText != null;
        if (reuse && speechUntil > 0 && speechText!.font != null) return true;
        if (speechPanel != null && speechPanel.gameObject.activeSelf) speechPanel.gameObject.SetActive(false);
        speechUntil = 0;
        if (Time.unscaledTime < retrySpeechFontAt) return false;
        retrySpeechFontAt = Time.unscaledTime + .5f;
        var dialogs = DialogUIManager.Instance;
        var shop = StoreUIManager.Instance;
        if (dialogs == null || shop == null || dialogs.clientBubble == null ||
            dialogs.clientBubble.textfield == null || shop.dialogBubbleList == null) return false;
        var native = dialogs.clientBubble.textfield;
        var sprites = shop.dialogBubbleList.spriteDictionary;
        if (sprites == null || !sprites.TryGetValue("defaultp",out var sprite) || sprite == null) return false;
        var selected = ChooseSpeechFont(native.font);
        if (selected == null)
        {
            if (reportedSpeechFont != "") Debug.Log("[COOKING_CAMERA_FONT] waiting for Chinese glyphs");
            reportedSpeechFont = "";
            return false;
        }
        retrySpeechFontAt = 0;
        if (!reuse) CreateSpeechPanel(sprite);
        var label = speechText!;
        label.text = "";
        label.font = selected;
        // A material from the LCD would sample a different atlas, even with
        // the correct font selected. Use the chosen font's own shared material.
        label.fontSharedMaterial = selected.material;
        label.fontStyle = selected == native.font ? native.fontStyle : FontStyles.Normal;
        label.enableAutoSizing = false;
        label.enableWordWrapping = true;
        label.fontSize = Mathf.Clamp(native.fontSize, 20, 23);
        var ink = native.color;
        ink.a = 1;
        label.color = ink;
        if (reportedSpeechFont != selected.name)
        {
            reportedSpeechFont = selected.name;
            Debug.Log("[COOKING_CAMERA_FONT] ready=" + reportedSpeechFont);
        }
        return true;
    }

    private static void CreateSpeechPanel(Sprite sprite)
    {
        speechPanel = Box("CameraSpeech",root!,0,0,1,1);
        // The group also covers TMP's generated fallback glyph submeshes.
        var group = speechPanel.gameObject.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        var plate = Box("Bubble",speechPanel,0,0,1,1);
        plate.anchorMin = Vector2.zero;
        plate.anchorMax = Vector2.one;
        plate.pivot = new Vector2(.5f,.5f);
        plate.offsetMin = plate.offsetMax = Vector2.zero;
        // The stock pointed sprite has a tail at its upper left corner.
        // Mirror only the image, never the glyphs, as the player turns.
        plate.localScale = InKitchen ? new Vector3(1,-1,1) : new Vector3(-1,1,1);
        var image = plate.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        speechText = Box("Line",speechPanel,14,InKitchen ? 8 : 14,1,1)
            .gameObject.AddComponent<TextMeshProUGUI>();
        speechText.raycastTarget = false;
        speechText.alignment = TextAlignmentOptions.MidlineLeft;
        speechText.richText = false;
        speechText.enableWordWrapping = true;
        speechText.overflowMode = TextOverflowModes.Truncate;
        speechText.margin = Vector4.zero;
        speechText.OnPreRenderText+=OnCameraTextReady;
    }

    // TMP has generated visible geometry. Do not count a queued line,
    // hidden panel, later page or reflow of the same utterance as a new line.
    private static void OnCameraTextReady(TMP_TextInfo info)
    {
        if (speechLogged || speechPending.Length==0 || speechPanel==null || speechText==null ||
            !ReferenceEquals(info.textComponent,speechText) || !speechPanel.gameObject.activeInHierarchy ||
            !speechText.isActiveAndEnabled || !CameraCanSpeak()) return;
        int count=Math.Min(speechText.maxVisibleCharacters,info.characterCount);
        for (int i=0;i<count;i++)
        {
            if (!info.characterInfo[i].isVisible) continue;
            speechLogged=true;
            Debug.Log($"[COOKING_CAMERA_SHOW] key={speechGroup} line={speechRow} cuts={speechCuts}");
            break;
        }
    }

    // Compare visible native bubbles without consuming or dismissing them.
    private static bool OverClientSpeech(RectTransform panel)
    {
        var dialogs=DialogUIManager.Instance;
        return dialogs!=null && (OverSpeech(panel,dialogs.clientBubble) || OverSpeech(panel,dialogs.playerBubble) ||
            OverSpeech(panel,dialogs.secBubble));
    }

    private static bool OverSpeech(RectTransform panel,TextBubble? client)
    {
        if (client==null) return false;
        var background=client.backgroundImage;
        var area=background!=null && background.isActiveAndEnabled ? background.rectTransform :
            client.textfield!=null && client.textfield.isActiveAndEnabled && !string.IsNullOrEmpty(client.textfield.text)
                ? client.textfield.rectTransform : null;
        if (area==null) return false;
        panel.GetWorldCorners(speechCorners);
        area.GetWorldCorners(nativeBubbleCorners);
        return speechCorners[0].x<nativeBubbleCorners[2].x && speechCorners[2].x>nativeBubbleCorners[0].x &&
               speechCorners[0].y<nativeBubbleCorners[2].y && speechCorners[2].y>nativeBubbleCorners[0].y;
    }

    private static void UpdateCameraSpeech(bool immediate=false)
    {
        try
        {
            if (speechPending.Length==0 && pendingMorning<0)
            {
                if (!immediate) UpdateCustomerComment();
                return;
            }
            if (!CameraCanSeePots())
            {
                pendingMorning=-1;
                CloseCameraSpeech();
                return;
            }
            if (CameraOverlayBlocking())
            {
                if (speechPending.Length!=0) CloseCameraSpeech();
                return;
            }
            if (root==null || movingParts.Count!=0 || NativeDialogueActive() ||
                PhoneUIManager.Instance?.phonePanel?.activeInHierarchy==true ||
                StoreUIManager.Instance?.pcScreenObject?.activeInHierarchy==true)
            {
                if (speechPending.Length!=0) DiscardCameraLine(!speechLogged);
                if (!immediate) UpdateCustomerComment();
                return;
            }
            if (!immediate && ResumeMorning()) return;
            if (!immediate) UpdateCustomerComment();
            if (speechPending.Length==0) return;
            float now=Time.unscaledTime;
            if (speechLogged && now-speechRequestedAt>=PotReadSeconds) provisionalPots.Clear();
            if (now-speechRequestedAt>16)
            {
                CloseCameraSpeech();
                return;
            }
            if (!PrepareCameraSpeech()) return;
            var panel=speechPanel!;
            var label=speechText!;
            if (speechUntil==0 || now>=speechUntil)
            {
                if (speechUntil!=0)
                {
                    if (!speechLogged) InterruptPotComment(true);
                    speechPending="";
                    speechRevealed=0;
                    panel.gameObject.SetActive(false);
                    return;
                }
                if (root.Find("camera") is not RectTransform eye) { CloseCameraSpeech(); return; }
                string line = speechPending.Replace("\r", "");
                float baseSize = Mathf.Clamp(label.fontSize, 20f, 23f);
                float edge = eye.anchoredPosition.x + (InKitchen ? eye.rect.xMax - 5 : eye.rect.xMin + 5);
                float maxBubbleW = InKitchen ? OrderLeft - 12 - edge : 580f;
                if (maxBubbleW < 120) { DiscardCameraLine(!speechLogged); return; }
                float padX = 28f;
                float padTop = InKitchen ? 8f : 14f;
                float padBottom = InKitchen ? 14f : 10f;
                float maxTextW = maxBubbleW - padX;
                float maxTextH = 80f;

                label.enableAutoSizing = false;
                label.enableWordWrapping = true;
                float chosenSize = baseSize;
                label.fontSize = chosenSize;
                Vector2 single = label.GetPreferredValues(line);
                bool fitsSingle = single.x <= maxTextW && line.IndexOf('\n') < 0;
                Vector2 wrapped = single;

                if (!fitsSingle)
                {
                    float[] candidates = { baseSize, 20f, 18f, 16.5f, 15f, 13.5f };
                    foreach (float candidate in candidates)
                    {
                        if (candidate > baseSize + 0.01f) continue;
                        chosenSize = candidate;
                        label.fontSize = chosenSize;
                        wrapped = label.GetPreferredValues(line, maxTextW, 0f);
                        if (wrapped.y <= maxTextH) break;
                    }
                }

                int width = fitsSingle
                    ? Mathf.Clamp(Mathf.CeilToInt(single.x + padX), 88, (int)maxBubbleW)
                    : Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(wrapped.x, maxTextW) + padX), 120, (int)maxBubbleW);
                int textW = width - (int)padX;
                Vector2 finalPref = fitsSingle ? single : label.GetPreferredValues(line, textW, 0f);
                int height = Mathf.Clamp(Mathf.CeilToInt(finalPref.y + padTop + padBottom), 50, (int)(maxTextH + padTop + padBottom));
                int textH = Math.Max(28, height - (int)(padTop + padBottom));

                float y = InKitchen ? Mathf.Max(-6, eye.anchoredPosition.y) : eye.anchoredPosition.y - 10;
                panel.sizeDelta = new Vector2(width, height);
                panel.anchoredPosition = new Vector2(InKitchen ? edge : edge - width, y);
                label.rectTransform.anchoredPosition = new Vector2(padX * 0.5f, -padTop);
                label.rectTransform.sizeDelta = new Vector2(textW, textH);
                label.fontSizeMax = chosenSize;
                label.fontSizeMin = 12f;
                label.enableAutoSizing = true;
                label.text = line;

                // A rebuild of the same view may change the available text width.
                int length = line.Length;
                speechStart = now - Math.Max(0, Math.Min(length, speechRevealed) - 1) / 21f;
                speechUntil = speechStart + Mathf.Clamp(1.8f + length * 0.115f, 2.6f, 8.5f);
            }
            if (OverClientSpeech(panel))
            {
                DiscardCameraLine(!speechLogged);
                return;
            }
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
            int prevRevealed = speechRevealed;
            speechRevealed=Math.Max(speechRevealed,Math.Min(label.text.Length,1+Mathf.FloorToInt((now-speechStart)*21f)));
            label.maxVisibleCharacters=Math.Min(label.text.Length,speechRevealed);
            if (speechRevealed > prevRevealed && speechRevealed <= label.text.Length && now - speechLastTickAt >= 0.095f)
            {
                char ch = label.text[speechRevealed - 1];
                if (!char.IsWhiteSpace(ch))
                {
                    var src = EmporiumAudioPlayer.Instance?.audioLampClick;
                    if (src != null && src.clip != null)
                    {
                        src.PlayOneShot(src.clip, 0.28f);
                        speechLastTickAt = now;
                    }
                }
            }
        }
        catch(Exception error)
        {
            // A transient client UI change must not tear down the room.
            CloseCameraSpeech();
            if (!speechWarning) Debug.LogWarning("[COOKING_CAMERA] "+error.Message);
            speechWarning=true;
        }
    }
}
#endif
