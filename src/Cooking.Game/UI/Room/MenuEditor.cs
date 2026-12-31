#if COOKING_WALL && COOKING_DINER
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed partial class RecipeNotebook
    {
        private readonly TMP_Text[] prices=new TMP_Text[RecipeMemory.Limit],limits=new TMP_Text[RecipeMemory.Limit],
            signs=new TMP_Text[RecipeMemory.Limit];
        private readonly Image[] marks=new Image[RecipeMemory.Limit],post=new Image[RecipeMemory.Limit];
        private readonly GameObject[] menuFields=new GameObject[RecipeMemory.Limit];
        private readonly TMP_Text[] matching=new TMP_Text[RecipeMemory.Limit];
        private int lastMenuChange,lastMenuDay;
        private const string EditHint="左键加，右键减，也可滚轮调整。按住 Shift 每次调十。";

        partial void BuildMenu(int i)
        {
            var strip=menuFields[i]=Box("menu",rows[i],454,0,376,76).gameObject;
            TMP_Text Number(int x,int width,bool price)
            {
                var area=Framed(strip.transform,x,8,width,60,Gleam,inset:true);
                for (int j=0;j<4;j++)
                {
                    Trim(area.rectTransform,width-11-j,20+2*j,1+2*j,2,Edge);
                    Trim(area.rectTransform,width-11-j,38-2*j,1+2*j,2,Edge);
                }
                var field=Wire(area);
                field.Change=delta=>ChangeListing(i,price,delta);
                field.Hint=show=>
                {
                    if (!Open || cards[i]==null || replacement!=null || remove>=0) return;
                    if (show) status.text=price && CookingGameplay.ReadListing(Data,i)?.Price==0 && cards[i]!.ReferencePrice>0
                        ? $"点一下采用参考价 {cards[i]!.ReferencePrice}，之后可用滚轮调整。" : EditHint;
                    else if (status.text==EditHint || status.text.StartsWith("点一下采用参考价",StringComparison.Ordinal))
                        status.text="点菜名翻看用料，拖入新菜可替换。";
                };
                return TextOn(Trim(area.rectTransform,4,5,width-20,49,Gleam),"",17,true);
            }
            prices[i]=Number(0,111,true);
            // Only this fixed caption and integer use the counter's TMP sprite.
            prices[i].richText=true;
            limits[i]=Number(115,103,false);
            var sources=Framed(strip.transform,222,8,72,60,Paper,()=>ToggleSources(i));
            matching[i]=TextOn(sources,"同类",17,true);
            var wire=sources.gameObject.GetComponent<Control>();
            wire.Hint=show=>
            {
                if(!Open||replacement!=null||remove>=0)return;
                if(show)status.text="同类可换原料。点一下指定这份的主料和产地。";
                else if(status.text.StartsWith("同类可换",StringComparison.Ordinal))status.text="点菜名翻看用料。";
            };
            var action=post[i]=Framed(strip.transform,298,8,78,60,Paper,()=>ChangeListing(i,null,0));
            signs[i]=TextOn(action,"",18,true);
            marks[i]=Area(action.rectTransform,57,5,16,16,Color.white);
            marks[i].raycastTarget=false;
            marks[i].sprite=CustomUIManager.Instance?.GetModSprite(ModEntry.Id,"dsk_menu_listed",true);
        }

        partial void RefreshMenu(int i,bool changing)
        {
            bool visible=VisibleRow(i)&&!changing && cards[i]!=null && CookingGameplay.MenuEnabled;
            menuFields[i].SetActive(visible);
            if (!visible) return;
            lastMenuDay=Math.Max(1,StoreStation.GetDayCounter());
            lastMenuChange=CookingGameplay.MenuChanges;
            var line=CookingGameplay.ReadListing(Data,i);
            var card=cards[i]!;
            bool same=line?.Revision==card.Revision;
            bool listed=same && line!.Listed;
            matching[i].text=same&&line!.FixedIngredients?"指定":"同类";
            int held=CookingGameplay.HeldForMenu(Data,i,lastMenuDay);
            int left=Math.Max(0,(line?.Remaining(lastMenuDay)??0)-held);
            marks[i].enabled=listed && marks[i].sprite!=null;
            prices[i].text=line==null ? "标价未知" : line.Price>0 ? $"标价\n{line.Price}{GeneralHelper.CreditIcon(false)}" :
                card.ReferencePrice>0 ? $"参考价\n{card.ReferencePrice}{GeneralHelper.CreditIcon(false)}" : "标价待定";
            limits[i].text=line==null ? "" : $"日限{line.Limit}\n"+
                (line.Limit==0 ? "不供应" : left>0?$"余{left}份":held>0?"已订满":"售罄");
            signs[i].text=line==null ? "" : !listed ? "挂出" : "收起";
            post[i].color=listed ? (left==0 ? TabletStyle.GREY_FACE : TabletStyle.GREEN)
                : new Color32(175,181,165,255);
            signs[i].color=listed ? Gleam : Ink;
            prices[i].color=limits[i].color=listed && left==0 ? Rust : Ink;
        }

        private void ToggleSources(int i)
        {
            if(!Open||!ReferenceEquals(OpenBook,this)||!Ready()||!VisibleRow(i)||
                replacement!=null||remove>=0||cards[i] is not { } card||
                CookingGameplay.ReadListing(Data,i) is not { } line)return;
            bool strict=line.Revision!=card.Revision||!line.FixedIngredients;
            if(!CookingGameplay.SetFixedIngredients(Data,i,card.Revision,strict))
            {
                status.text="这份没有能核对的主料来源。";
                return;
            }
            generation++;
            RefreshMenu(i,false);
            status.text=strict?"这道菜须用原样主料，已有订单不变。":"允许同类主料替换，保留原做法和口味。";
        }

        private void ChangeListing(int i,bool? price,int delta)
        {
            if (!Open || !ReferenceEquals(OpenBook,this) || !Ready() || !VisibleRow(i) || replacement!=null || remove>=0 ||
                cards[i] is not { } card || CookingGameplay.ReadListing(Data,i) is not { } line) return;
            if (lastMenuChange!=CookingGameplay.MenuChanges || lastMenuDay!=Math.Max(1,StoreStation.GetDayCounter()))
            {
                generation++;
                Refresh("供应情况已变，请重新确认。");
                return;
            }
            bool listed=line.Revision==card.Revision && line.Listed;
            if (price==null) listed=!listed;
            else
            {
                int step=Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 10 : 1;
                int adjust(int value)=>(int)Math.Clamp((long)value+delta*step,0,int.MaxValue);
                if (price.Value) line.Price=line.Price==0 && delta>0 && card.ReferencePrice>0
                    ? card.ReferencePrice : adjust(line.Price);
                else line.Limit=adjust(line.Limit);
                if (line.Price==0 || line.Limit==0) listed=false;
            }
            if (!CookingGameplay.EditListing(Data,i,card.Revision,line.Price,line.Limit,listed))
            {
                int held=CookingGameplay.HeldForMenu(Data,i,lastMenuDay);
                status.text=held>line.Remaining(lastMenuDay) ? $"还有{held}份已订，不能再减了。" :
                    line.Price==0 || line.Limit==0 ? "先定标价和每天供应的份数。" :
                    "这道菜的做法或口味不全，暂时挂不出。";
                return;
            }
            generation++;
            RefreshMenu(i,false);
            status.text=price!=null ? EditHint : listed ? $"已挂出{Caption(card.Name)}，成交价在柜台商量。" :
                "已收起，点过这道菜的客人仍按原单。";
        }

        private void LateUpdate()
        {
            if (!ready || !InKitchen || movingParts.Count!=0 || tab==null || !PlayerStore.HasInstance ||
                !ReferenceEquals(owner,PlayerStore.Instance))return;
            int day=Math.Max(1,StoreStation.GetDayCounter());
            if(day==lastMenuDay&&lastMenuChange==CookingGameplay.MenuChanges)return;
            generation++;
            lastMenuDay=day;
            lastMenuChange=CookingGameplay.MenuChanges;
            if(!Open) { NoticeOnCover(); return; }
            if(ReferenceEquals(OpenBook,this))Refresh();
        }
    }
}
#endif
