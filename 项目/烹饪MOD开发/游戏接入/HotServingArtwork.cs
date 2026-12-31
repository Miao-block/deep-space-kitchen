#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static partial class ServingArtwork
    {
        private static List<ItemSpriteModifier>? HotServingArtwork(FinishedPortion serving)
        {
            if (CustomUIManager.Instance is not { } ui || ui == null ||
                ui.GetModSprite(ModEntry.Id,PlateId,true) == null) return null;
            if(serving.Preparation.Count==1 && serving.Preparation[0].Dough is {Form:"裹浆奶冻" or "奶冻块"} cube &&
                ui.GetModSprite(ModEntry.Id,CubeKey(CubeStage(cube,serving.Preparation[0].Charring)),true) is { } block)
                return new List<ItemSpriteModifier>
                {
                    new(ui.GetModSprite(ModEntry.Id,PlateId,true),Vector2.zero,0,false,0,false,Color.white),
                    new(block,new Vector2(8,-8),0,false,1,false,Color.white)
                };
            var shape=serving.HotShape();
            var marks=SurfaceArt.Plate(serving);
            if(shape==null && marks==default && serving.ColdDressing is not ("sprinkle" or "drizzle"))return null;
            var pieces = new List<ItemSpriteModifier>(5);
            bool Add(string kind)
            {
                var sprite = ui.GetModSprite(ModEntry.Id,kind,true);
                if (sprite == null || sprite.rect.width != 32 || sprite.rect.height != 32) return false;
                pieces.Add(new ItemSpriteModifier(sprite,Vector2.zero,0,false,pieces.Count,false,Color.white));
                return true;
            }
            void Accent(SurfaceArt.Mark mark)
            {
                if(mark!=SurfaceArt.Mark.None)
                    pieces.Add(new ItemSpriteModifier(SurfaceArt.Layer(mark,true),Vector2.zero,0,false,pieces.Count,false,Color.white));
            }
            // A generic hot plate already includes its food. Keep it under the
            // finish instead of returning an empty plate when there is no pastry.
            if (!Add(shape==null?PlatedFoodId:"cooking_served_"+shape))return null;
            if(shape=="pie" && serving.Sear(shape) && marks.Heat==SurfaceArt.Mark.None && !Add("cooking_served_sear"))return null;
            Accent(marks.Oil);
            Accent(marks.Heat);
            Accent(marks.Finish);
            return pieces;
        }
    }
}
#endif
