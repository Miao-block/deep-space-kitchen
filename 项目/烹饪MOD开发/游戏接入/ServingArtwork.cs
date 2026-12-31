#if COOKING_WALL
using System.Runtime.CompilerServices;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    static partial void ReleaseServingArt(GameItem item) => ServingArtwork.Clear(item);

    // The game's sprite manager owns all textures. A plate owns only a short list
    // of modifiers and a link to its previous provider. No composite sprite cache.
    internal static partial class ServingArtwork
    {
        private static readonly ConditionalWeakTable<GameItem, Layers> attached = new();
        private static readonly LinkedList<WeakReference<GameItem>> live = new();
        private static readonly List<WeakReference<GameItem>> suspended = new();

        private static WeakReference<PlayerStore>? suspendedFor;
        private static int sinceSweep;
        private static WeakReference<PlayerStore>? Shop() => PlayerStore.HasInstance
            ? new WeakReference<PlayerStore>(PlayerStore.Instance) : null;
        private static bool SameShop(WeakReference<PlayerStore>? shop) => shop == null ||
            PlayerStore.HasInstance && shop.TryGetTarget(out var owner) && ReferenceEquals(owner,PlayerStore.Instance);

        private sealed class Layers
        {
            internal readonly Func<GameItem,List<ItemSpriteModifier>>? Original;
            internal readonly LinkedListNode<WeakReference<GameItem>> Node;
            internal readonly List<ItemSpriteModifier> Pieces;
            internal readonly WeakReference<PlayerStore>? Owner = Shop();

            internal Layers(GameItem item, List<ItemSpriteModifier> pieces)
            {
                Original = item.getItemSpriteModifierForItemFunc;
                Pieces = pieces;
                Node = live.AddLast(new WeakReference<GameItem>(item));
            }

            internal List<ItemSpriteModifier> Read(GameItem item)
            {
                var before = Original?.Invoke(item);
                if (before is not { Count: > 0 }) return Pieces;
                var all = new List<ItemSpriteModifier>(before.Count + Pieces.Count);
                all.AddRange(before);
                all.AddRange(Pieces);
                return all;
            }
        }

        // Native UpdateInnateModSprite uses the same top-left pivot and background
        // offset on the real and ghost rotators. Convert centre pixels to corners.
        internal static Vector2 Corner(int cell) => cell == 6
            ? new Vector2(14,-5) : new Vector2(8 + 6 * (cell % 3), -10 - 7 * (cell / 3));

        private static string SpriteKey(char shape) => shape switch
        {
            'r' => "cooking_cold_round", 'l' => "cooking_cold_leaf",
            'f' => "cooking_cold_fruit", 'm' => "cooking_cold_meat",
            'd' => "cooking_cold_dough", _ => "cooking_cold_mixed"
        };

        private static Color Pigment(char color) => color switch
        {
            'R' => new Color32(251,91,66,255), 'G' => new Color32(156,213,90,255),
            'P' => new Color32(201,130,225,255), 'Y' => new Color32(255,215,113,255),
            'M' => new Color32(228,126,103,255), _ => new Color32(211,159,86,255)
        };

        // A chopped tube onion already has its own xG code. Keep the six
        // centres fixed so saved arrangements and 5px sauces remain aligned.
        private static bool AddColdPiece(CustomUIManager ui,List<ItemSpriteModifier> layers,int cell,string code)
        {
            var piece=ColdPreview(ui,code,out Color ink);
            if(piece==null)return false;
            var offset=Corner(cell);
            if(piece.rect.width==9)offset+=new Vector2(-2,2);
            layers.Add(new ItemSpriteModifier(piece,offset,0,false,0,false,ink));
            return true;
        }

        private static Sprite? yellowBoat,redBoat;

        // The same nine-pixel cell is shown in the tray and on the plate.
        // Two staggered rows of pale flesh sit in the intact coloured peel.
        private static Color32[] BoatPixels(bool red)
        {
            var ink=new[] {new Color32(0,0,0,0),new Color32(87,54,56,255),
                red?new Color32(126,55,63,255):new Color32(121,100,49,255),
                red?new Color32(173,76,69,255):new Color32(172,152,68,255),
                new Color32(201,163,96,255),new Color32(165,113,72,255),new Color32(224,205,152,255)};
            string[] rows={"000000000","000440000","046546400","366464540","334545332",
                "023333320","002322210","000111000","000000000"};
            var pixels=new Color32[81];
            for(int y=0;y<9;y++)
                for(int x=0;x<9;x++)pixels[(8-y)*9+x]=ink[rows[y][x]-'0'];
            return pixels;
        }

        private static Sprite FruitBoat(bool red)
        {
            ref Sprite? saved=ref (red?ref redBoat:ref yellowBoat);
            if(saved!=null)return saved;
            var tex=new Texture2D(9,9,TextureFormat.RGBA32,false)
                {name="Fruit peel",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(BoatPixels(red));
            tex.Apply(false,true);
            return saved=Sprite.Create(tex,new Rect(0,0,9,9),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }

        private static void ClearFruit(ref Sprite? fruit)
        {
            if(fruit!=null)SurfaceArt.ReleaseGenerated(fruit);
            fruit=null;
        }

        internal static Sprite? ColdPreview(CustomUIManager ui,string code,out Color ink)
        {
            ink=Color.white;
            if(string.IsNullOrEmpty(code)||code.Length!=3||ui==null)return null;
            if(code is "bR0" or "bY0")return FruitBoat(code[1]=='R');
            var cut = (CutLevel)(code[2] - '0');
            bool minced = cut is CutLevel.Minced or CutLevel.VeryFinelyMinced;
            string shape = code[0] switch
            {
                'r' => "round", 'l' => "leaf", 'f' => "fruit", 'm' => "meat", 'd' => "dough",
                'x' when code[1] == 'G' && cut != CutLevel.Whole => "onion", _ => "mixed"
            };
            var key = minced ? "mince" : cut == CutLevel.Whole ? shape : shape + "_cut";
            var piece = ui.GetModSprite(ModEntry.Id,"cooking_cold_cluster_" + key,true);
            if (piece == null || piece.rect.width != 9 || piece.rect.height != 9)
            {
                key = cut == CutLevel.Whole ? SpriteKey(code[0]) :
                    minced ? "cooking_cold_mince" : "cooking_cold_slice";
                piece = ui.GetModSprite(ModEntry.Id,key,true);
                if (piece == null || piece.rect.width != 5 || piece.rect.height != 5) return null;
            }
            ink = (code[0],code[1]) switch
            {
                ('x','G') => new Color32(232,250,170,255),
                ('r','G') => new Color32(105,219,145,255),
                _ => Pigment(code[1])
            };
            return piece;
        }

        private static List<ItemSpriteModifier>? ColdLayers(GameItem item, FinishedPortion serving)
        {
            if (ColdPlateArt.Copy(serving.ColdLayout,serving.ColdArtwork) is not { } cells ||
                CustomUIManager.Instance is not { } ui || ui == null ||
                ui.GetModSprite(ModEntry.Id,PlateId,true) == null) return null;
            if (OvernightProduct(item) == ColdRecipe.Pudding &&
                ui.GetModSprite(ModEntry.Id,"cooking_plated_night_pudding",true) is { } pudding &&
                pudding != null && pudding.rect.width == 32 && pudding.rect.height == 32)
            {
                var puddingLayers=new List<ItemSpriteModifier>{new(pudding,Vector2.zero,0,false,0,false,Color.white)};
                if(serving.DressedPudding)AddTopDressing(puddingLayers,serving);
                return puddingLayers;
            }
            if (serving.ColdDressing is { } style && DressingArtwork(ui,cells,style) is { } styled)
                return styled;
            // Old recipes and incomplete dressing sheets retain the legacy
            // seasoning marker above the six portions.
            var layers = new List<ItemSpriteModifier>(7);
            bool Add(int cell, string code)
            {
                var sprite = ui.GetModSprite(ModEntry.Id,SpriteKey(code[0]),true);
                if (sprite == null || sprite.rect.width != 5 || sprite.rect.height != 5) return false;
                layers.Add(new ItemSpriteModifier(sprite,Corner(cell),0,
                    code[2] >= '3',0,false,Pigment(code[1])));
                return true;
            }
            for (int i = 0; i < 6; i++)
                if (!string.IsNullOrEmpty(cells[i]) && !AddColdPiece(ui,layers,i,cells[i])) return null;
            if (Seasonings.Values.Any(d => serving.Ingredients.Contains(d.Name)) && !Add(6,"xB0")) return null;
            return layers;
        }

        internal static bool Bind(GameItem item, FinishedPortion? serving, out bool refresh)
        {
            refresh = item != null && Detach(item);
            if (item == null || serving == null) return false;
            try
            {
                var pieces = serving.ColdLayout != null ? ColdLayers(item,serving) : HotServingArtwork(serving);
                if (pieces is not { Count: > 0 }) return false;
                if(serving.ColdLayout==null)AddTopDressing(pieces,serving);
                if (++sinceSweep >= 32) Sweep();
                var layer = new Layers(item,pieces);
                attached.Add(item,layer);
                item.getItemSpriteModifierForItemFunc = layer.Read;
                refresh = true;
                return true;
            }
            catch (Exception error)
            {
                Detach(item);
                Warn(error);
                return false;
            }
        }

        private static bool Detach(GameItem item)
        {
            if (!attached.TryGetValue(item,out var layer)) return false;
            attached.Remove(item);
            live.Remove(layer.Node);
            if (item.getItemSpriteModifierForItemFunc == layer.Read)
                item.getItemSpriteModifierForItemFunc = layer.Original;
            layer.Pieces.Clear();
            return true;
        }

        private static bool warned;
        private static void Warn(Exception error)
        {
            if (warned) return;
            warned = true;
            UnityEngine.Debug.LogWarning("[ServingArtwork] " + error.Message);
        }

        internal static void Refresh(GameItem item)
        {
            if (item is not GameItemElement view || view.IsDestroyed()) return;
            try { view.HandleInnateModSprite(); }
            catch (Exception error)
            {
                if (Detach(item)) item.SetSprite(ModEntry.Id,PlatedFoodId);
                Warn(error);
            }
        }

        internal static void Clear(GameItem item)
        {
            if (!Detach(item) || item is GameItemElement view && view.IsDestroyed()) return;
            item.SetSprite(ModEntry.Id,PlatedFoodId);
            Refresh(item);
        }

        // A discarded shop need not send Destroy for every item. Prune at load
        // and in small batches of new dishes, never from an update callback.
        internal static void Sweep()
        {
            sinceSweep = 0;
            for (var node = live.First; node != null;)
            {
                var next = node.Next;
                if (!node.Value.TryGetTarget(out var item) || !attached.TryGetValue(item,out var layer))
                    live.Remove(node);
                else if (!SameShop(layer.Owner) || item is GameItemElement view && view.IsDestroyed())
                    Clear(item);
                node = next;
            }
        }

        internal static void ClearAll()
        {
            Sweep();
            if (live.Count > 0) suspendedFor = Shop();
            while (live.First is { } node)
            {
                if (node.Value.TryGetTarget(out var item) && attached.TryGetValue(item,out _))
                {
                    suspended.Add(node.Value);
                    Clear(item);
                }
                else live.RemoveFirst();
            }
            ClearDressings();
            ClearFruit(ref redBoat);
            ClearFruit(ref yellowBoat);
            SurfaceArt.Clear();
        }

        internal static void RestoreAll()
        {
            if (SameShop(suspendedFor))
            {
                foreach (var weak in suspended)
                    if (weak.TryGetTarget(out var item) && item.identifier == PlatedFoodId &&
                        !(item is GameItemElement view && view.IsDestroyed()) &&
                        ReadServing(item) is { IsConsumed:false } portion)
                        ApplyServingIcon(item,false,portion);
            }
            suspended.Clear();
            suspendedFor = null;
        }
    }
}
#endif
