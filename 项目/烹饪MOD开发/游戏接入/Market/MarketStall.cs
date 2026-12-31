#if COOKING_WALL
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed partial class MarketScreen
    {
        private const int StallSize=6;
        private static readonly string[][] Counters={
            new[]{"meat","fish","egg","fungus","noodle","flour"},
            new[]{"root","veg","apple","pear","fresh"},
            new[]{"salt","oil","soy","pepper","chili","sugar"},
            new[]{"water","milk","tea"}
        };
        private (string Name,string Face,string Line) Keeper()
        {
            if(view==MarketPlace.Guild)return ("林筠 · 供销窗口","femaleEng1",
                "整箱按件扣额度。满仓可晚点领。");
            if(view==MarketPlace.Upper)return ("瑞德 · 保税仓","femaleUpper3",
                buyer.Invite || book.UpperMember?"玻璃柜里的进口货，一件一签。":"先找上层区进口食品商买一批货，请他写封推荐函。");
            if(view==MarketPlace.Back)return buyer.Underground>=50?
                ("黑鸦 · 转运人","maleLower9","别问从哪来的。截获品上的赃物标记还在。"):
                ("老柯 · 看门人","maleBM2","一手交钱，一手交货。这条道不做预订。");
            return page switch {
                0=>("鲁叔 · 肉铺","maleLower2","合成肉压得结实，两边都煎一下才香。"),
                1=>("阿苗 · 菜摊","femaleLower2","冷运酸梨，鲜切趁早。"),
                2=>("陈姨 · 佐料","femaleLower8","盐、油、酱油分着卖。买多少，看你有几口锅。"),
                _=>("老骆 · 水站","maleEng2","水价连瓶一起算。这批每瓶两升，基础水质。")};
        }
        private readonly List<Action> refresh=new();
        private RectTransform? slip;
        private void ShowKeeper(MarketPlace area,string face,string name,string line)
        {
            int x=area switch {MarketPlace.Guild=>600,MarketPlace.Upper=>588,MarketPlace.Back=>616,_=>628};
            // A 288×211 prefab includes blank space above the head. The opaque
            // shoulder line ends at y≈630, just behind the rear counter rail.
            Picture(body!,Icon(face),x-268,239,536,393);
            var sign=Fixture(body!,Part.Name,x-148,152,296,76,Panel);
            Words(sign,name,28,5,240,58,25,Accent(area));
            var hit=Fill(body!,x-148,320,296,306,Color.clear,true);
            var speaker=hit.gameObject.AddComponent<MarketFocus>();
            int serial=drawSerial;
            speaker.Hover=on=>
            {
                if(ghost==null && detail!=null && serial==drawSerial)detail.text=on?line:Hint;
            };
        }
        private void ShowStall()
        {
            var (name,face,line)=Keeper();
            ShowKeeper(view,face,name,line);
            if(receipt)return;
            var all=MarketCatalog.Goods.Where(g=>g.Place==view && MarketAvailable(g)).ToArray();
            int pages=view==MarketPlace.Lower?Counters.Length:Math.Max(1,(all.Length+StallSize-1)/StallSize);
            page=Math.Clamp(page,0,pages-1);
            int per=(all.Length+pages-1)/pages;
            var list=view==MarketPlace.Lower?Counters[page].Select(id=>all.FirstOrDefault(g=>g.Code==id)).
                Where(g=>g!=null).Cast<MarketGood>().ToArray():all.Skip(page*per).Take(per).ToArray();
            if(pages>1)
            {
                string[] titles={"肉铺","菜摊","佐料","水站"};
                int width=view==MarketPlace.Lower?108:156;
                for(int i=0;i<pages;i++)
                {
                    int idx=i;
                    string title=view==MarketPlace.Lower?titles[i]:"第 "+(i+1)+" 架";
                    Key(body!,title,24+i*(width+4),988,width,68,()=>{if(page==idx)return;page=idx;note="";Redraw();},
                        i==page?Amber:Tin,24);
                }
            }
            if(view==MarketPlace.Lower)
                Key(body!,"维修门",488,988,148,68,Knock,Slate);
            else if(view==MarketPlace.Guild && !book.Registered)
                Key(body!,"商户登记",376,988,236,68,()=>ConfirmService(MarketService.Register),Moss);
            else if(view==MarketPlace.Upper && buyer.Invite && !book.UpperMember)
                Key(body!,"办理会员",376,988,236,68,()=>ConfirmService(MarketService.Join),Moss);
            else if(view==MarketPlace.Back)
                Key(body!,"回到摊市",376,988,236,68,()=>Jump(MarketPlace.Lower),Rust);
            tableArea=Box("table",body!,24,632,1416,324);
            if(list.Length==0)Words(tableArea,"本摊暂时缺货",0,60,1416,116,27,Paper);
            bool allLocked=MarketCatalog.Terms(view,buyer,book).Allowance==0 ||
                view==MarketPlace.Guild && list.All(g=>buyer.Chef<g.Minimum) ||
                view==MarketPlace.Back && (delivery==MarketDelivery.Tomorrow ||
                    list.All(g=>MarketCatalog.UndergroundRank(buyer,book)<g.Minimum));
            for(int i=0;i<list.Length;i++)
            {
                int pitch=Math.Min(396,1416/list.Length);
                int cx=708+pitch*(2*i-list.Length+1)/2;
                Product(list[i],cx,pitch,allLocked);
            }
        }

        private static string ShortName(MarketGood g)=>g.Code switch
        {
            "oil"=>"合成植物油","water"=>"饮用水 2 L","pear" or "gf5"=>"冷运酸梨",
            "stolen"=>"截获苹果","cache"=>"截获牛排","rare"=>"异星原料",
            "earth"=>"地球苹果","tomato"=>"精选红茄","butter"=>"天然黄油","mars"=>"火星土豆","cargo"=>"人源碎肉","unknown"=>"不明来源肉","spice"=>"放射性盐",
            _=>g.Name
        };
        private void Product(MarketGood g,int cx,int pitch,bool allLocked)
        {
            int width=Math.Min(232,pitch-4),mid=width/2;
            var product=Box("goods "+g.Code,tableArea!,cx-mid,0,width,320);
            var source=Icon(g.Item);
            // The item's own transparent bottom margin must meet the contact
            // shadow. No texture readback (native atlases can be non-readable).
            (int h,int foot,int span)=g.Item switch
            {
                MarketCatalog.Meat=>(176,33,155),MarketCatalog.Root=>(192,42,94),
                "cooking_leaf_cabbage"=>(156,10,150),
                "cooking_vat_egg"=>(168,5,65),"cooking_meat_fungus"=>(172,27,96),
                "cooking_dry_noodle"=>(156,15,141),"cooking_synthetic_flour"=>(153,14,131),
                "cooking_vat_fillet"=>(168,21,158),"cooking_sour_pear"=>(144,18,111),
                "cooking_hydro_apple"=>(136,17,104),"cooking_test_oil"=>(170,6,88),
                "cooking_soy"=>(168,16,76),"large_bottled_water"=>(176,9,100),
                CookingGameplay.EarthWineId=>(176,6,62),"cooking_earth_egg"=>(88,6,171),
                "cooking_dream_moss"=>(96,12,140),"raw_meat"=>(117,5,178),
                "cooking_earth_steak"=>(164,15,158),
                "small_raw_meat"=>(154,24,110),"fat_meat"=>(164,35,137),
                "dream_dust"=>(145,9,84),"nutrifruit"=>(148,18,135),
                _=>(148,17,128)
            };
            bool fruit=g.Item is "cooking_hydro_apple" or "cooking_sour_pear" or "cooking_red_tomato";
            if(fruit && source!=null)
            {
                Fixture(product,Part.Shadow,mid-79,164,160,32);
                void Piece(int x,int y,int scale,bool back)
                {
                    int dx=mid+x-scale/2;
                    var outline=new Color32(65,47,76,255);
                    Picture(product,source,dx-3,y,scale,scale,outline);
                    Picture(product,source,dx+3,y,scale,scale,outline);
                    Picture(product,source,dx,y+3,scale,scale,outline);
                    Picture(product,source,dx,y-3,scale,scale,outline);
                    Picture(product,source,dx,y,scale,scale,back?new(217,211,220,255):null);
                }
                Piece(0,53,88,true);Piece(-31,101,92,true);Piece(34,100,96,false);
            }
            else if(source!=null)
            {
                Fixture(product,Part.Shadow,mid-span/2,164,span,32);
                int sw=(int)Math.Round(h*source.rect.width/(double)source.rect.height);
                Picture(product,source,mid-sw/2,180+foot-h,sw,h);
            }
            var tag=Fixture(product,Part.Tag,mid-82,218,168,96,view==MarketPlace.Upper?new(216,222,205,255):Paper);
            Words(tag,ShortName(g),9,16,142,33,21,Ink);
            int cost=MarketCatalog.UnitPrice(g,buyer,book);
            string unit=g.Units>1?$" / {g.Units}件":fruit?" / 件":"";
            var price=Words(tag,$"{cost} ₵"+unit,8,48,144,34,g.Units>1?21:23,Maroon);
            var mark=Fixture(product,Part.Stamp,mid+41,164,76,44,Moss);
            var countText=Words(mark,"",1,0,70,38,21,Ivory);
            var locked=Fixture(product,Part.Stamp,mid-53,176,108,42,Slate);
            var reason=Words(locked,"",2,0,100,38,19,Paper);
            var highlight=Box("focus",product,mid-80,223,160,84);
            Fill(highlight,14,75,132,4,Maroon);
            Fill(highlight,0,12,5,62,Amber);
            Fill(highlight,149,12,5,62,Amber);
            highlight.gameObject.SetActive(false);
            WireGood(Fill(product,0,0,width,320,Color.clear,true),g,true,highlight.gameObject);
            refresh.Add(()=>
            {
                int count=Lots(g);
                bool available=Left(g)>0;
                mark.gameObject.SetActive(count>0);countText.text="×"+count;
                locked.gameObject.SetActive(count==0 && !available && !allLocked);
                if(!available && !allLocked)reason.text=LimitLabel(g);
                price.color=available||count>0?Maroon:Faded;
            });
        }

        private string LimitLabel(MarketGood g)
        {
            if(g.Place==MarketPlace.Upper && !buyer.Invite && !book.UpperMember)return "需推荐函";
            if(g.Place==MarketPlace.Guild && !book.Registered)return "需登记";
            if(g.Place==MarketPlace.Guild && buyer.Chef<g.Minimum)return "声望 "+g.Minimum;
            if(g.Place==MarketPlace.Back && delivery==MarketDelivery.Tomorrow)return "仅现货";
            if(g.Place==MarketPlace.Back && MarketCatalog.UndergroundRank(buyer,book)<g.Minimum)return "需熟客";
            if(Pieces+g.Units>MarketCatalog.MaxUnits)return "筐已满";
            if(book.Used(Period,g)+Lots(g)*g.Units>=g.Limit)return "已售完";
            return "额度不足";
        }

        private void DrawCart()
        {
            cartArea=Box("basket",body!,1456,252,448,694);
            var till=register=Fixture(cartArea,Part.Till,0,404,448,288);
            var count=Words(till,"",54,60,164,48,24,Dusk,TextAlignmentOptions.MidlineLeft);
            var total=Words(till,"",212,56,164,54,31,Sea,TextAlignmentOptions.MidlineRight);
            var funds=Words(till,"",54,102,320,34,21,Ivory,TextAlignmentOptions.MidlineLeft);
            void Choice(string title,int i,MarketDelivery mode,string caption)
            {
                Key(till,title,22+136*i,174,132,66,()=>Mode(mode),delivery==mode?Paper:Slate,22,caption);
            }
            Choice("装在背包",0,MarketDelivery.Carry,"装背包");
            Choice("送到厨房",1,MarketDelivery.Shelve,"送厨房");
            Choice("预订明日",2,MarketDelivery.Tomorrow,"订明早");
            var checkout=Key(body!,"核对货单",1500,988,360,68,()=>
            {
                if(basket.Count==0)return;
                receipt=true;note="";basketPage=0;Redraw();
            },Moss,25);
            var empty=Key(body!,"采购筐是空的",1500,988,360,68,null,Slate,22);
            refresh.Add(()=>
            {
                checkout.transform.parent!.gameObject.SetActive(Pieces>0);
                empty.transform.parent!.gameObject.SetActive(Pieces==0);
                count.text=Pieces==0?"采购筐":$"共 {Pieces} 件";
                total.text=Charge+" ₵";total.color=Charge>buyer.Cash?Amber:Sea;
                funds.text=Charge>buyer.Cash?$"现款 {buyer.Cash}　还差 {Charge-buyer.Cash} ₵":
                    Pieces==0?$"现款 {buyer.Cash} ₵　拖到这里":$"现款 {buyer.Cash}　余 {buyer.Cash-Charge} ₵";
            });
            RefreshCart(true);
        }

        private readonly List<Action> updateRows=new();
        private void RefreshCart(bool changed)
        {
            if(cartArea==null)return;
            if(quota!=null)quota.text=QuotaText();
            foreach(var update in refresh)update();
            if(changed)
            {
                if(fromSlip)hovered=null;
                updateRows.Clear();ClearObject(slip);slip=null;
                int pages=Math.Max(1,(basket.Count+BasketSize-1)/BasketSize);
                basketPage=Math.Clamp(basketPage,0,pages-1);
                int rows=Math.Min(BasketSize,basket.Count-basketPage*BasketSize);
                if(rows>0)PrintSlip(rows,pages);
            }
            foreach(var update in updateRows)update();
            if(detail!=null)detail.text=hovered==null?Hint:Describe(hovered);
        }
        private void PrintSlip(int rows,int pages)
        {
            int top=pages==1?14:70,height=rows*58+top+10;
            var sheet=slip=Fixture(cartArea!,Part.Slip,48,432-height,360,height,Print);
            if(pages>1)
            {
                if(basketPage>0)Key(sheet,"上页",22,12,96,50,()=>{basketPage--;RefreshCart(true);},Slate,20);
                if(basketPage+1<pages)Key(sheet,"下页",232,12,96,50,()=>{basketPage++;RefreshCart(true);},Slate,20);
                Words(sheet,$"{basketPage+1}/{pages}",125,13,102,40,21,Ink);
            }
            // First line stays beside the printer throat as new lines appear.
            for(int i=0;i<rows;i++)
            {
                var entry=basket[basketPage*BasketSize+i];
                var g=MarketCatalog.Find(entry.Code)!;
                int y=top+(rows-1-i)*58;
                var line=Box("bill "+g.Code,sheet,16,y,316,58);
                Picture(line,Icon(g.Item),2,3,48,48);
                Words(line,ShortName(g),56,4,135,46,21,Ink,TextAlignmentOptions.MidlineLeft);
                var amount=Words(line,"",192,5,70,44,21,Maroon,TextAlignmentOptions.MidlineRight);
                Fill(line,0,55,314,2,new(149,109,78,106));
                var focus=Fill(line,0,0,264,54,new(156,92,47,36));
                focus.gameObject.SetActive(false);
                WireGood(Fill(line,0,0,264,54,Color.clear,true),g,false,focus.gameObject);
                Key(line,"−",270,3,48,50,()=>Adjust(g,-Step()),Rust,21);
                updateRows.Add(()=>amount.text=g.Units>1?Lots(g)+"箱":"×"+Lots(g));
            }
        }
        private void Mode(MarketDelivery mode)
        {
            if(mode==MarketDelivery.Tomorrow && !MarketCatalog.CanReserve(buyer,book))
            {Say("商户登记后，厨师声望达到 40 可以预订。");return;}
            if(mode==MarketDelivery.Tomorrow && Held(MarketPlace.Back)>0)
            {Say("维修通道只交现货，请先分开结账。");return;}
            if(delivery==mode)return;
            delivery=mode;note="";Redraw();
        }
        // Cost, footprint and the selected destination stay on the same slip.

        // The sprite rectangle is only a packing estimate; actual checkout
        // checks each native GridShape against the target grid, including holes.
        private string Footprint()
        {
            int total=0;
            foreach(var entry in basket)
            {
                var g=MarketCatalog.Find(entry.Code)!;
                var sprite=Icon(g.Item);
                if(sprite==null)return "按实物落位";
                total+=Mathf.CeilToInt(sprite.rect.width/16)*Mathf.CeilToInt(sprite.rect.height/16)*g.Units*entry.Lots;
            }
            return "约占 "+total+" 格";
        }
    }
}
#endif
