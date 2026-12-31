#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static partial class ServingArtwork
    {
        // At most twelve views of the two original sheets, shared by all
        // plates. Never copy the texture or draw over an unoccupied cell.
        private static readonly Sprite?[,] dressings = new Sprite?[2,6];

        private static void ClearDressings()
        {
            foreach (var sprite in dressings)
                if (sprite != null) UnityEngine.Object.Destroy(sprite);
            Array.Clear(dressings,0,dressings.Length);
        }

        private static Sprite? DressingCell(Sprite sheet, int row, int cell)
        {
            if (sheet.texture == null) return null;
            var crop = dressings[row,cell];
            if (crop != null && crop.texture == sheet.texture) return crop;
            if (crop != null) UnityEngine.Object.Destroy(crop);
            var rect = sheet.rect;
            var offset = Corner(cell);
            var region = new Rect(rect.x + offset.x,rect.yMax + offset.y - 5,5,5);
            return dressings[row,cell] = Sprite.Create(sheet.texture,region,new Vector2(.5f,.5f),
                sheet.pixelsPerUnit,0,SpriteMeshType.FullRect);
        }

        private static void AddTopDressing(List<ItemSpriteModifier> layers,FinishedPortion meal)
        {
            if(meal.ColdDressing is not ("sprinkle" or "drizzle")||
                CustomUIManager.Instance is not {} ui || ui==null)return;
            var sheet=ui.GetModSprite(ModEntry.Id,"cooking_cold_"+meal.ColdDressing,true);
            if(sheet==null||sheet.rect.width!=32||sheet.rect.height!=32)return;
            for(int n=1;n<6;n+=3)
            {
                var mark=DressingCell(sheet,meal.ColdDressing=="drizzle"?0:1,n);
                if(mark!=null)layers.Add(new ItemSpriteModifier(mark,Corner(n),0,false,layers.Count,false,
                    meal.DressedPudding?new Color32(255,125,112,255):Color.white));
            }
        }

        private static List<ItemSpriteModifier>? DressingArtwork(CustomUIManager ui,string[] cells,string style)
        {
            try
            {
                Sprite? sheet = null;
                if (style is "drizzle" or "sprinkle")
                {
                    sheet = ui.GetModSprite(ModEntry.Id,"cooking_cold_" + style,true);
                    if (sheet == null || sheet.rect.width != 32 || sheet.rect.height != 32) return null;
                }
                var layers = new List<ItemSpriteModifier>(sheet == null ? 6 : 12);
                for (int i = 0; i < 6; i++)
                {
                    var code = cells[i];
                    if (string.IsNullOrEmpty(code)) continue;
                    if (!AddColdPiece(ui,layers,i,code)) return null;
                    if (sheet == null) continue;
                    var topping = DressingCell(sheet,style == "drizzle" ? 0 : 1,i);
                    if (topping == null) return null;
                    layers.Add(new ItemSpriteModifier(topping,Corner(i),0,false,1,false,Color.white));
                }
                return layers;
            }
            catch (Exception error)
            {
                Warn(error);
                return null;
            }
        }
    }
}
#endif
