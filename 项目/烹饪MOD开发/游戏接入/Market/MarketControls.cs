#if COOKING_WALL
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace ProbablyStolenCooking.Integration;

// No GameItem is created by a pointer gesture. The image belongs only to
// this one draw of the stall. A stale drag cannot charge or place a new item.
internal sealed class MarketPick:MonoBehaviour,IPointerClickHandler,IScrollHandler,
    IBeginDragHandler,IDragHandler,IEndDragHandler,IPointerEnterHandler,IPointerExitHandler
{
    internal Action<int>? Change;
    internal Action<PointerEventData>? Begin;
    internal Action<PointerEventData,bool>? Drag;
    internal Action<bool>? Hover;
    public void OnPointerEnter(PointerEventData data)=>Hover?.Invoke(true);
    public void OnPointerExit(PointerEventData data)=>Hover?.Invoke(false);
    public void OnPointerClick(PointerEventData data)
    {
        if(data.dragging || !data.eligibleForClick)return;
        if(data.button==PointerEventData.InputButton.Left)Change?.Invoke(1);
        else if(data.button==PointerEventData.InputButton.Right)Change?.Invoke(-1);
    }
    public void OnScroll(PointerEventData data)
    {
        if(!data.dragging && data.scrollDelta.y!=0)Change?.Invoke(data.scrollDelta.y>0?1:-1);
    }
    public void OnBeginDrag(PointerEventData data)
    {
        if(Drag==null)return;
        data.eligibleForClick=false;
        if(data.button!=PointerEventData.InputButton.Left)return;
        Begin?.Invoke(data);
    }
    public void OnDrag(PointerEventData data)
    {
        if(data.button==PointerEventData.InputButton.Left)Drag?.Invoke(data,false);
    }
    public void OnEndDrag(PointerEventData data)
    {
        if(data.button==PointerEventData.InputButton.Left)Drag?.Invoke(data,true);
    }
}

internal sealed class MarketFocus:MonoBehaviour,IPointerEnterHandler,IPointerExitHandler
{
    internal Action<bool>? Hover;
    public void OnPointerEnter(PointerEventData data)=>Hover?.Invoke(true);
    public void OnPointerExit(PointerEventData data)=>Hover?.Invoke(false);
}

internal static partial class WallPreview
{
    private sealed partial class MarketScreen
    {
        private const int BasketSize=5,TicketSize=3;
        private static readonly Color32 Ink=new(40,28,47,255),Faded=new(118,92,82,255),
            Slate=new(66,59,79,255),Tray=new(84,74,84,255),Tin=new(82,96,108,255),
            Paper=new(226,208,171,255),Ivory=new(255,237,199,255),Amber=new(247,189,100,255),
            Moss=new(64,114,104,255),Sea=new(162,226,193,255),Rust=new(153,71,57,255),
            Dusk=new(198,181,165,255),Blue=new(64,98,120,255),
            Panel=new(40,34,56,255),Print=new(232,218,185,255),Maroon=new(133,51,46,255);
        private static readonly string[] Titles={"下区摊市","厨师协会","上区保税仓","维修通道"};
        private static string Place(MarketPlace place)=>Titles[(int)place];
        private static string Suffix(MarketGood g)=>g.Units==1?"件":"箱";
        private static Color32 Accent(MarketPlace place)=>place switch
        {MarketPlace.Guild=>Sea,MarketPlace.Upper=>new(166,221,235,255),MarketPlace.Back=>new(246,153,121,255),_=>Amber};
        private static Image Fill(Transform parent,int x,int y,int w,int h,Color32 color,bool hit=false)
        {
            var img=Box("trim",parent,x,y,w,h).gameObject.AddComponent<Image>();
            img.color=color;img.raycastTarget=hit;return img;
        }
        private static TMP_Text Words(Transform parent,string line,int x,int y,int w,int h,int point,Color32 color,
            TextAlignmentOptions alignment=TextAlignmentOptions.Center)
        {
            var area=Box("text",parent,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            if(font!=null)area.font=font;
            area.raycastTarget=false;area.richText=false;
            area.fontSize=point;area.color=color;area.alignment=alignment;
            area.enableAutoSizing=true;
            area.fontSizeMax=point;area.fontSizeMin=Mathf.Min(17,point);
            area.enableWordWrapping=true;
            area.overflowMode=TextOverflowModes.Ellipsis;area.text=line;
            return area;
        }
        private RectTransform? repeatGuard;
        private float guardUntil;
        private bool Signing=>receipt || offer!=null || cancelId!=0;
        private Image Command(Transform place,string label,int w,int h,Action? press)
        {
            place.name=label;
            var hit=Fill(place,0,0,w,h,Color.clear,press!=null);
            if(press==null)return hit;
            int serial=drawSerial;
            var button=hit.gameObject.AddComponent<Button>();
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            button.targetGraphic=hit;
            hit.color=Color.white;
            var cols=button.colors;
            cols.normalColor=Color.clear;cols.highlightedColor=new Color(1,1,.8f,.14f);
            cols.pressedColor=new Color(0,0,0,.18f);cols.selectedColor=Color.clear;
            cols.fadeDuration=0;button.colors=cols;
            button.onClick.AddListener(()=>
            {
                if(ghost!=null || hit==null || !hit.gameObject.activeInHierarchy || !Accept(serial))return;
                // The same screen point can become a delivery key or a new
                // purchase after a payment. Intercept only a second tap on
                // the old button, without freezing the shop or moving controls.
                var corner=hit.transform.position;
                bool signing=Signing;
                var before=book;
                press();
                if(panel!=null && drawSerial!=serial && (signing!=Signing || !ReferenceEquals(before,book)))
                {
                    ClearObject(repeatGuard);
                    repeatGuard=Fill(panel,0,0,w,h,Color.clear,true).rectTransform;
                    repeatGuard.name="settled press";
                    repeatGuard.position=corner;
                    guardUntil=Time.unscaledTime+.36f;
                }
            });
            return hit;
        }
        private Image Key(Transform parent,string label,int x,int y,int w,int h,Action? press,
            Color32 color,int size=23,string? caption=null)
        {
            var place=Fixture(parent,Part.Key,x,y,w,h,press==null?Slate:color);
            bool light=color.Equals(Amber) || color.Equals(Sea) || color.Equals(Paper);
            Words(place,caption??label,6,0,w-12,h-7,size,press==null?Dusk:light?Ink:Ivory);
            return Command(place,label,w,h,press);
        }
        private static Sprite? Icon(string id)
        {
            if(id==CookingGameplay.EarthWineId)
                return RenderHandler.TryLoadFromAtlas("Items/items_winemaking","bottle4");
            // The client's SpriteDict contains portraits only. These are the
            // same atlas and slice keys used by the native item factories.
            string? sheet=id switch {
                "nutrifruit"=>"Items/items_hydroponic_plant",
                "large_bottled_water"=>"Items/water_container3",
                "raw_meat" or "small_raw_meat" or "fat_meat"=>"Items/items_food",
                "dream_dust"=>"Items/items_medical",
                _=>null
            };
            if(sheet!=null)return RenderHandler.TryLoadFromAtlas(sheet,id=="large_bottled_water"?"large":id);
            var mods=ModLoader.Mods.Find(m=>m.Manifest?.ID==ModEntry.Id)?.Sprites;
            if(mods!=null && (mods.TryGetValue(id+"_large",out var sprite) || mods.TryGetValue(id,out sprite)) &&
                sprite!=null)return sprite;
            var atlas=SpriteDict.Instance;
            if(atlas!=null && atlas.spriteDictionary!=null && atlas.spriteDictionary.TryGetValue(id,out var native))
                return native;
            return null;
        }
        private static void Picture(Transform on,Sprite? source,int x,int y,int w,int h,Color32? tint=null)
        {
            if(source==null)return;
            var img=Fill(on,x,y,w,h,tint??Color.white);
            img.sprite=source;img.preserveAspect=true;
        }
        private int Step()=>Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)?5:1;
        private MarketGood? hovered,dragging;
        private bool fromSlip,dragFromStall;
        private RectTransform? cartArea,tableArea,register;
        private TMP_Text? quota;
        private void ForgetGhost()
        {
            if(ghost!=null){ghost.SetActive(false);UnityEngine.Object.Destroy(ghost);}
            ghost=null;dragging=null;
            if(detail!=null)detail.text=hovered!=null?Describe(hovered):Hint;
        }
        private string Describe(MarketGood g)
        {
            var unit=g.Units==1?"":$"　每箱 {g.Units} 件";
            string special=g.Code switch
            {
                "water"=>"　水质 98.00%",
                "stolen" or "cache" or "smuggled"=>"　赃物",
                _=>""
            };
            string adjust=fromSlip?"右键减或拖回台面　Shift ×5":Lots(g)>0?"右键减　滚轮调量　Shift ×5":"左键加　可拖至收银机　Shift ×5";
            string availability=Left(g)>0?$"周限 {g.Limit} 件　可加 {Left(g)} {Suffix(g)}　·　{adjust}":Restriction(g);
            return $"{Place(g.Place)} · {g.Name}{unit}{special}　库存 {stock.GetValueOrDefault(g.Item)}　待领 {book.Incoming(g.Item)}\n"+availability;
        }
        private void WireGood(Image tile,MarketGood g,bool stall,GameObject highlight)
        {
            var control=tile.gameObject.AddComponent<MarketPick>();
            int serial=drawSerial;
            bool Enabled()=>tile!=null && tile.gameObject.activeInHierarchy && Accept(serial);
            control.Change=n=>{if(ghost==null && Enabled())Adjust(g,n*Step());};
            control.Hover=on=>
            {
                if(detail==null || drawSerial!=serial || highlight==null || !tile.gameObject.activeInHierarchy)return;
                highlight.SetActive(on);
                if(on){hovered=g;fromSlip=!stall;}
                else if(hovered==g && fromSlip!=stall)hovered=null;
                if(ghost==null)detail.text=hovered!=null?Describe(hovered):Hint;
            };
            void Move(PointerEventData data)
            {
                if(panel!=null && ghost!=null && dragging==g && dragFromStall==stall &&
                    RectTransformUtility.ScreenPointToWorldPointInRectangle(panel,data.position,
                    data.pressEventCamera,out var point))ghost.transform.position=point;
            }
            // Only a fresh pointer press may create the preview. Moving the
            // mouse after cancelling a drag with Esc must never revive it.
            control.Begin=data=>
            {
                if(!Enabled() || panel==null || ghost!=null)return;
                var held=Box("picked",panel,0,0,112,104);
                ghost=held.gameObject;dragging=g;dragFromStall=stall;
                Fixture(held,Part.Shadow,8,80,96,20);
                Picture(held,Icon(g.Item),8,0,96,92);
                held.pivot=new Vector2(.5f,.5f);
                if(detail!=null)detail.text=stall?"拖到右手边的收银机或小票上放下。":"拖回左边柜台，放回这份货。";
                Move(data);
            };
            control.Drag=(data,end)=>
            {
                if(drawSerial!=serial)return;
                if(end)
                {
                    if(ghost==null || dragging!=g || dragFromStall!=stall)return;
                    var hit=data.pointerCurrentRaycast.gameObject;
                    var target=stall?register:tableArea;
                    bool valid=Enabled() && panel!=null && target!=null && hit!=null &&
                        hit.transform.IsChildOf(panel) && (RectTransformUtility.RectangleContainsScreenPoint(
                            target,data.position,data.pressEventCamera) || stall && slip!=null &&
                            RectTransformUtility.RectangleContainsScreenPoint(slip,data.position,data.pressEventCamera));
                    ForgetGhost();
                    if(valid)Adjust(g,stall?Step():-Step());
                    return;
                }
                Move(data);
            };
        }
        private static void ClearObject(RectTransform? target)
        {
            if(target==null)return;
            target.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(target.gameObject);
        }
        private string Hint
        {
            get
            {
                if(note.Length>0)return note;
                if(receipt)return delivery==MarketDelivery.Tomorrow?
                    "按到货周占额度。满仓留货，退订时返还未交货款。":
                    "按实物形状装货。整单放不下时保留采购筐，不扣款。";
                if(cancelId!=0)return "只退未交付部分。上周的额度不能转入本周。";
                if(offer!=null)return "核对金额后再办理。返回保留已签合同。";
                if(office)return OfficeStatus();
                if(view==MarketPlace.Back && delivery==MarketDelivery.Tomorrow)return "这里只交现货，请选装背包或送厨房。";
                if(view==MarketPlace.Back && page>0 && MarketCatalog.UndergroundRank(buyer,book)<1)return "先与接头人多做几天生意，这批货只留给熟客。";
                if(view==MarketPlace.Guild && !book.Registered)return "凭厨师证登记，厨师声望需达到 0。";
                if(view==MarketPlace.Guild && buyer.Chef<80 && page==0)return "整箱批发需要厨师声望 80。散货在下一架。";
                return Keeper().Line;
            }
        }
        private void Redraw()
        {
            if(panel==null || !Current)return;
            ClearObject(repeatGuard);repeatGuard=null;
            drawSerial++;detail=quota=null;hovered=null;ForgetGhost();ClearObject(body);
            tableArea=cartArea=register=null;fromSlip=false;updateRows.Clear();
            refresh.Clear();slip=null;
            body=Box("market",panel,0,0,1920,1080);
            var background=Box("dock",body,0,0,1920,1080).gameObject.AddComponent<RawImage>();
            background.raycastTarget=false;
            if(choice){background.texture=MarketScenery.DrawExit();ShowDoor();return;}
            var face=office?MarketPlace.Guild:view;
            if(!scenes.TryGetValue(face,out var scene))scenes[face]=scene=MarketScenery.Draw(face);
            background.texture=scene;
            DrawHeader();
            if(office){ShowOffice();WarehouseSheet();}
            else
            {
                ShowStall();
                if(receipt)DrawReceipt();else DrawCart();
            }
            int x=office?608:receipt?396:668;
            detail=Words(body,Hint,x,982,(office||receipt?1880:1452)-x,86,23,Ivory,TextAlignmentOptions.MidlineLeft);
        }

        private void ShowDoor()
        {
            void Entry(int x,int w,string label,Color32 tint,Action visit)
            {
                var opening=Box("entry",body!,x,144,w,612);
                Words(opening,label,48,14,w-96,68,33,tint);
                var lamp=Fill(opening,55,83,w-110,6,tint);
                lamp.gameObject.SetActive(false);
                var hit=Command(opening,label,w,612,visit);
                hit.gameObject.AddComponent<MarketFocus>().Hover=on=>lamp.gameObject.SetActive(on);
            }
            Entry(240,568,"去食品集散层",Amber,()=>Jump(MarketPlace.Lower));
            Entry(1140,580,"照常夜间外出",Sea,()=>OrdinaryOuting(door));
            Key(body!,"留在店里",828,904,264,72,CloseMarket,Tin,25);
        }
        private int Balance(MarketPlace zone)
        {
            int allowed=MarketCatalog.Terms(zone,buyer,book).Allowance;
            return Math.Max(0,allowed-book.Used(Period,zone)-Held(zone));
        }
        private string QuotaText()
        {
            var terms=MarketCatalog.Terms(view,buyer,book);
            var when=Period==buyer.Week?"本周":"下周";
            if(terms.Allowance==0)return terms.Title;
            string rate=terms.Percent switch
            {
                100=>"原价",>100=>$"加价 {terms.Percent-100}%",90=>"九折",80=>"八折",
                70=>"七折",85=>"八五折",65=>"六五折",_=>$"减价 {100-terms.Percent}%"
            };
            return $"{terms.Title}　{rate}　{when}余 {Balance(view)}/{terms.Allowance} 件";
        }
        private void DrawHeader()
        {
            var stage=office?MarketPlace.Guild:view;
            string when=phase==PlayerStore.StoreState.MORNING?"早市":"晚市";
            var head=Fixture(body!,Part.Station,24,16,432,112,Panel);
            Words(head,$"{Place(stage)}　第 {day} 天　{when}",30,9,372,42,24,Accent(stage));
            quota=Words(head,office?$"厨师声望 {buyer.Chef}　　现款 {buyer.Cash} ₵":QuotaText(),
                25,50,382,42,21,Ivory);
            Key(body!,"回店",1752,28,132,60,CloseMarket,Tray,22);
            if(office || receipt)
            {
                if(office)Key(body!,"继续挑货",1552,28,184,60,()=>Jump(view),Tin,22);
                return;
            }
            Key(body!,"订单与仓库",1540,28,196,60,()=>{office=true;cancelId=0;offer=null;note="";Redraw();},Tin,22);
            void Arrow(MarketPlace zone,bool west,bool near,int row=0)
            {
                string label=Place(zone);
                var key=west?KeyCode.A:KeyCode.D;
                bool hint=near && !KeyBindHelper.Bindings.Any(b=>KeyBindHelper.Get(b.id)==key);
                var r=Fixture(body!,west?Part.West:Part.East,west?0:1656,136+row*76,264,72,Panel);
                int start=west?68:8;
                Words(r,label,start+(hint && !west?44:0),6,hint?134:184,54,23,Ivory);
                if(hint)Words(r,west?"A":"D",west?206:12,6,44,54,21,Amber);
                Command(r,label,264,72,()=>Jump(zone));
            }
            if(view==MarketPlace.Lower || view==MarketPlace.Back)
            {
                Arrow(MarketPlace.Guild,true,view!=MarketPlace.Back);
                Arrow(MarketPlace.Upper,false,view!=MarketPlace.Back);
            }
            else
            {
                bool west=view==MarketPlace.Upper;
                Arrow(MarketPlace.Lower,west,true);
                Arrow(west?MarketPlace.Guild:MarketPlace.Upper,west,false,1);
            }
        }
    }
}
#endif
