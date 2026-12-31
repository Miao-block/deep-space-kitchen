#if COOKING_WALL
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // PaperStarters.NewBook silently substitutes a blank notebook if a starter
    // is missing. Text put only in its slots would then be completely invisible.
    private static PaperBookData StationPaper(string id, string title, bool card)
    {
        const string sheet = "tutorial_sheet";
        var book = PaperStarters.NewBook(card ? "business_card" : sheet, id, title);
        var page = book.pages[0];
        string face = card ? "business_card_template" : sheet;
        if (book.background != face || book.GetTemplate(page.template) == null)
        {
            book = new PaperBookData { id = id, title = title, background = face, zoomable = !card };
            page = new PaperPageData { name = title };
            book.pages.Add(page);
            var dims = card ? new Vector2(200, 125) : new Vector2(220, 320);
            book.chrome = PaperStarters.DefaultChrome(dims, 2f, close: true, zoom: !card,
                flip: false, pageIndicator: false);
            void Field(string name, float top, float height, bool heading, bool body = false)
            {
                page.elements.Add(new PaperElementData
                {
                    type = "text", id = name, slot = name, style = heading ? "title" : "body",
                    x = card ? 12 : 16, y = top, w = card ? 176 : 188, h = height,
                    fontSize = heading ? 11.5f : 7.5f, align = body ? "left" : "center",
                    valign = body ? "top" : "middle", wrap = !heading
                });
            }
            if (card)
            {
                Field("name", 14, 16, true);
                Field("role", 32, 12, false);
                Field("contact", 62, 50, false);
            }
            else
            {
                Field("title", 20, 18, true);
                Field("body", 46, 250, false, true);
            }
        }
        // These are the design sizes of the shipped faces; preserve the native
        // 2x display and title margins even if the sprite catalog is unavailable.
        book.designWidth = card ? 200 : 220;
        book.designHeight = card ? 125 : 320;
        book.width = book.designWidth * 2;
        book.height = book.designHeight * 2;
        return book;
    }
}

// Only fill missing kitchen paper faces or chrome. Inventory icons and other
// mods' content must fall through, even on builds without PaperAssetCatalog.
[HarmonyPatch(typeof(PaperAssets), nameof(PaperAssets.Resolve))]
internal static class PaperAssetCatalogFallbackPatch
{
    private static readonly Dictionary<string, Sprite> stock = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Sprite> drawn = new(StringComparer.Ordinal);
    private static bool searched;

    private static bool PaperKey(string key) => key is "business_card_template" or "tutorial_sheet"
        or "notebook_manual" or "paper_buttons_close1" or "paper_buttons_screen_0"
        or "paper_buttons_l_1" or "paper_buttons1";

    private static void Postfix(string key, string modId, ref Sprite? __result)
    {
        if (modId != ModEntry.Id || __result != null || !PaperKey(key)) return;
        if (!searched)
        {
            foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sprite == null) continue;
                string name = sprite.name;
                if (PaperKey(name) && !stock.ContainsKey(name)) stock.Add(name, sprite);
            }
            searched = true;
        }
        if (stock.TryGetValue(key, out var existing) && existing != null)
        {
            __result = existing;
            return;
        }
        if (!drawn.TryGetValue(key, out var custom) || custom == null)
            drawn[key] = custom = Draw(key);
        __result = custom;
    }

    internal static void Release()
    {
        searched = false;
        stock.Clear();
        if (drawn.Count != 0) ReleaseDrawn();
    }

    // Keep Unity texture access out of an unload that never created a fallback.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ReleaseDrawn()
    {
        foreach (var art in drawn.Values)
        {
            if (art == null) continue;
            var texture = art.texture;
            UnityEngine.Object.Destroy(art);
            if (texture != null) UnityEngine.Object.Destroy(texture);
        }
        drawn.Clear();
    }

    private static Sprite Draw(string key)
    {
        var (w, h) = key switch
        {
            "business_card_template" => (200, 125),
            "tutorial_sheet" => (220, 320),
            "notebook_manual" => (314, 402),
            _ => (14, 15)
        };
        var pixels = new Color32[w * h];
        void Block(int x, int y, int width, int height, Color32 ink)
        {
            for (int row = y; row < y + height; row++)
                for (int col = x; col < x + width; col++) pixels[(h - 1 - row) * w + col] = ink;
        }

        if (key == "notebook_manual")
        {
            Color32 paper = new(196, 196, 176, 255), edge = new(168, 174, 165, 255);
            Color32 metal = new(95, 104, 104, 255), dark = new(68, 70, 76, 255);
            Block(16, 1, w - 16, h - 2, edge);
            Block(17, 2, w - 19, h - 4, paper);
            // Rings occupy the margin only; the first printed column starts at 31.
            for (int y = 27; y < h - 10; y += 42)
            {
                Block(23, y - 1, 7, 8, dark);
                Block(2, y, 26, 6, dark);
                Block(1, y + 1, 26, 4, metal);
                Block(4, y + 1, 20, 1, edge);
                Block(3, y + 3, 13, 1, dark);
            }
        }
        else if (w > 14) Block(0, 0, w, h, new Color32(213, 210, 184, 255));
        else
        {
            // The station uses freestanding ink marks on paper, no button plates.
            Color32 ink = new(121, 116, 110, 255);
            if (key == "paper_buttons_screen_0")
            {
                Block(4, 1, 10, 2, ink); Block(12, 1, 2, 9, ink);
                Block(1, 4, 10, 2, ink); Block(1, 12, 10, 2, ink);
                Block(1, 4, 2, 10, ink); Block(9, 4, 2, 10, ink);
            }
            else if (key == "paper_buttons_close1")
            {
                for (int i = 0; i < 11; i++)
                {
                    Block(1 + i, i + 2, 3, 2, ink);
                    Block(10 - i, i + 2, 3, 2, ink);
                }
            }
            else for (int i = -6; i <= 6; i++)
            {
                int dx = Math.Abs(i);
                Block(key == "paper_buttons1" ? 9 - dx : 1 + dx, 7 + i, 4, 1, ink);
            }
        }
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = ModEntry.Id + "_" + key + "_fallback";
        return sprite;
    }
}
#endif
