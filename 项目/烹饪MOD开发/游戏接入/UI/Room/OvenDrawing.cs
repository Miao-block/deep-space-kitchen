#if COOKING_WALL
using Bake=ProbablyStolenCooking.Integration.CookingGameplay.Oven;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static OvenDrawing? ovenDrawing;

    private static void BuildOvenArt()
    {
        var site=RoomGeometry.OvenBlank;
        if(!OvenInstalled)
        {
            var blank=Art("oven_blank",site);
            blank.raycastTarget=true;
            blank.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=
                "烤箱预留位 · 取得 II 级厨师证后联系维修站";
            return;
        }
        Art("oven_body",site);
        ovenDrawing=new OvenDrawing();
        var door=Art("_ovenDoor",site.X+8,site.Y+8,208,136,ToggleOvenDoor);
        BuildOvenControls(door.gameObject);
    }

    private sealed class OvenDrawing
    {
        private readonly Image tray=Art("_ovenShelf",0,0,192,32);
        private int sampleCount,shelfFrame=-1,offsetY=-1,pending;
        private readonly Image food=Art("_ovenFood",RoomGeometry.OvenBlank);
        private readonly Image[] buns={Bun(0),Bun(1),Bun(2)};
        private readonly Shadow rim;
        private readonly Image topGlaze=Sauce(64),lowerGlaze=Sauce(91);
        private readonly Image tear=Art("_ovenBreak",RoomGeometry.OvenBlank);
        private readonly Image element=Art("_ovenHeat",RoomGeometry.OvenBlank);
        private readonly Image lamp=Art("_ovenLamp",RoomGeometry.OvenBlank);
        private readonly Image glass=Art("_ovenGlass",RoomGeometry.OvenBlank);
        private int doorFrame=-1,foodFrame=-1,heatFrame=-1,lightFrame=-1;
        private float opening,nextRefresh;
        private bool open,running,loaded,done;

        internal OvenDrawing()
        {
            tray.raycastTarget=false;
            // The same silhouette, lit at the top edge through the dark door.
            rim=buns[0].gameObject.AddComponent<Shadow>();
            rim.effectColor=new Color32(255,230,183,255);
            rim.effectDistance=new Vector2(-1.5f,1.5f);
            open=Bake.Open;
            opening=open?1:0;
            Tick(true);
        }

        private static void Frame(Image image,string key,int value,ref int previous)
        {
            if(value==previous)return;
            image.sprite=value<0?null:CookingArt.Sprite(key+(key=="oven_food"?value.ToString("D2"):value.ToString()));
            image.color=image.sprite!=null?Color.white:Color.clear;
            previous=value;
        }

        internal static int FoodFrame(string name,double skin,double charring)
        {
            int shape=name.Contains("饼") || name.Contains("披萨") || name.Contains("片") ? 1 :
                name.Contains("吐司") || name.Contains("面包") || name.Contains("卷") ? 2 :
                name.Contains("派") || name.Contains("塔") || name.Contains("馅") || name.Contains("酥") ? 3 : 0;
            return shape*10+(charring>=45?3:skin>=90?2:skin>=45?1:0);
        }

        private static Image Bun(int index)
        {
            var image=Art("_ovenBun"+index,0,0,48,36);
            image.preserveAspect=true;
            return image;
        }
        private static Image Sauce(int y)
        {
            var site=RoomGeometry.OvenBlank;
            return Art("_ovenSauce",site.X+92,site.Y+y,40,8);
        }
        private static void Glaze(Image image,ProbablyStolenCooking.Core.GrillFace? face)
        {
            bool coated=face!=null && (face.Glazed||face.Wet>0);
            image.enabled=coated;
            if(!coated)return;
            image.sprite=CookingArt.Sprite(face!.Wet>0?"grill_wet":"grill_dry");
            image.color=image.sprite!=null?Color.white:Color.clear;
        }
        private void DrawTray()
        {
            bool hasSamples=DrawSamples();
            int foodIndex=loaded && !hasSamples?FoodFrame(Bake.Name,Bake.Batch.Surface,Bake.Batch.Brown):-1;
            Frame(food,"oven_food",foodIndex,ref foodFrame);
            var faces=loaded && pending==0?Bake.Faces:null;
            Glaze(topGlaze,faces?.A);
            Glaze(lowerGlaze,faces?.B);
        }
        // Use the ingredient identity, never a name guessed from the player's
        // labels. Dough keeps its own oven stages, and plated leftovers are plates.
        private static (Sprite? Icon,int Count,Color Ink) TrayIcon()
        {
            var ui=CustomUIManager.Instance;
            if(Bake.Pending>0)
                return (ui?.GetModSprite(ModEntry.Id,"cooking_plated_food",true),Math.Min(Bake.Pending,3),Color.white);
            if(Bake.Buns>0)
            {
                int stage=Bake.Batch.Brown>=25?2:Bake.Batch.Brown>=3?1:0;
                int count=(int)Math.Min(3,decimal.Ceiling(decimal.Round(Bake.Buns,12)));
                return (CookingArt.Sprite("oven_bun"+stage),count,Color.white);
            }
            var part=Bake.Food;
            if(part==null || ui==null)return default;
            foreach(var prepared in part.PreviousPreparation)
                if(prepared.Dough!=null)return default;
            Sprite? sprite=null;
            var ids=part.Contents.Material.IngredientAmountsById;
            if(ids.Count==1)
                foreach(var pair in ids)
                    if(pair.Value>0 && pair.Key.StartsWith("cooking_",StringComparison.Ordinal))
                        sprite=ui.GetModSprite(ModEntry.Id,pair.Key,true);
            if(sprite==null)sprite=ui.GetModSprite(ModEntry.Id,"cooking_reheat_food",true);
            return (sprite,1,RoastColor(Bake.Batch.Surface,Bake.Batch.Brown));
        }

        private static Color RoastColor(double skin,double brown)=>brown>=45?new Color32(162,124,106,255):
            brown>=25?new Color32(202,147,117,255):skin>=90?new Color32(239,178,126,255):
            skin>=45?new Color32(255,220,169,255):Color.white;

        private bool DrawSamples()
        {
            var (icon,count,ink)=loaded?TrayIcon():default;
            if(icon==null)count=0;
            rim.enabled=count==1 && ink!=Color.white && Bake.Batch.Brown>=45;
            // The artwork is a sample. Only the readout gives the full count.
            if(count!=sampleCount){sampleCount=count;offsetY=-1;}
            for(int i=0;i<buns.Length;i++)
            {
                var bun=buns[i];
                bun.sprite=i<count?icon:null;
                bun.color=i<count?ink:Color.clear;
            }
            return count>0;
        }

        private void Slide()
        {
            int frame=18*sampleCount+OvenShelf.Frame(Bake.BathWater,Bake.BathRaised,opening>=.99f && ovenPanel?.HighlightEdge==true);
            if(shelfFrame!=frame)
            {
                shelfFrame=frame;
                tray.sprite=OvenShelf.Image(frame);
                tray.color=Color.white;
            }
            int depth=Mathf.RoundToInt(opening*8);
            tray.enabled=depth>0||Bake.BathWater>0;
            if(depth==offsetY)return;
            offsetY=depth;
            var site=RoomGeometry.OvenBlank;
            int offset=sampleCount==0?0:(3-sampleCount)*25,y=-site.Y-depth;
            tray.rectTransform.anchoredPosition=new Vector2(site.X+16,y-68);
            food.rectTransform.anchoredPosition=new Vector2(site.X,y);
            tear.rectTransform.anchoredPosition=new Vector2(site.X+offset,y);
            topGlaze.rectTransform.anchoredPosition=new Vector2(site.X+92,y-64);
            lowerGlaze.rectTransform.anchoredPosition=new Vector2(site.X+92,y-91);
            for(int i=0;i<sampleCount;i++)
                buns[i].rectTransform.anchoredPosition=new Vector2(site.X+40+offset+50*i,y-58);
        }

        internal void Tick(bool initial=false)
        {
            float now=Time.unscaledTime;
            bool changed=open!=Bake.Open||running!=Bake.Running||loaded!=Bake.Loaded||done!=Bake.Done||
                pending!=Bake.Pending;
            if(initial||changed||now>=nextRefresh)
            {
                open=Bake.Open;running=Bake.Running;loaded=Bake.Loaded;done=Bake.Done;pending=Bake.Pending;
                nextRefresh=now+.2f;
                DrawTray();
                if(loaded && pending==0 && Bake.Batch.Broken)
                {
                    if(tear.sprite==null)tear.sprite=CookingArt.Sprite("oven_break");
                    tear.color=tear.sprite!=null?Color.white:Color.clear;
                }
                else if(tear.sprite!=null){tear.sprite=null;tear.color=Color.clear;}
                Frame(lamp,"oven_lamp",running?0:done||open?1:-1,ref lightFrame);
                int phase=running && !open ? (Bake.Heat>=Bake.Target ? 0 : ((int)(now*2)&1)) : -1;
                Frame(element,"oven_heat",phase,ref heatFrame);
            }
            opening=Mathf.MoveTowards(opening,open?1:0,Mathf.Min(.33f,Time.deltaTime*4.2f));
            Slide();
            Frame(glass,"oven_door",Mathf.RoundToInt(opening*3),ref doorFrame);
        }
    }
}
#endif
