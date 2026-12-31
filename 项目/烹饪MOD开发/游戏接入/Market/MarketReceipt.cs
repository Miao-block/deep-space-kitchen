#if COOKING_WALL
using ProbablyStolenCooking.Core;
using TMPro;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed partial class MarketScreen
    {
        // Illustrate only the lots on this page. No item factory, inventory
        // slot or cash operation runs until the player signs the quote.
        private void DisplayLot(string id,int units,int cx,int floor,int size,bool mark)
        {
            var sprite=Icon(id);
            if(sprite==null)return;
            int n=Math.Min(units,4);
            int rise=n==1?0:size/7;
            int sw=(int)sprite.rect.width,sh=(int)sprite.rect.height;
            int placedWidth=size*sw/Math.Max(sw,sh);
            int placedHeight=size*sh/Math.Max(sw,sh);
            int margin=id switch
            {
                MarketCatalog.Root or "fat_meat"=>7,
                MarketCatalog.Meat=>6,
                "cooking_meat_fungus" or "small_raw_meat"=>5,
                "cooking_vat_fillet" or "cooking_guild_permit" or "nutrifruit"=>4,
                "cooking_dry_noodle" or "cooking_synthetic_flour" or "large_bottled_water"=>3,
                "cooking_vat_egg" or CookingGameplay.EarthWineId=>1,
                _=>Math.Max(1,sh/10)
            };
            int foot=placedHeight*margin/sh;
            int shadow=placedWidth+(n>1?size/3:0);
            Fixture(body!,Part.Shadow,cx-shadow/2,floor-24,shadow,36);
            for(int i=n-1;i>=0;i--)
            {
                int x=cx-placedWidth/2+(n==1?0:(i%2==1?size/7:-size/7));
                Picture(body!,sprite,x,floor-placedHeight+foot-5-i*rise,placedWidth,placedHeight,
                    i==0?null:new UnityEngine.Color32(223,218,228,255));
            }
            if(mark)
            {
                var badge=Fixture(body!,Part.Stamp,cx+size/6,floor-21,80,48,Moss);
                Words(badge,"×"+units,2,1,72,40,21,Ivory);
            }
        }
        private void PackPreview(string id,int count,string name)
        {
            DisplayLot(id,count,560,842,164,false);
            var label=Fixture(body!,Part.Name,332,864,456,80,Panel);
            Words(label,name,30,5,392,63,22,Paper);
        }
        private void DrawReceipt()
        {
            const int perSheet=6;
            int sheets=Math.Max(1,(basket.Count+perSheet-1)/perSheet);
            basketPage=Math.Clamp(basketPage,0,sheets-1);
            int rows=Math.Min(perSheet,basket.Count-basketPage*perSheet);
            int h=428+rows*68;
            var paper=Fixture(body!,Part.Folder,1060,952-h,828,h,Print);
            Fixture(paper,Part.Clip,310,0,196,40);
            Words(paper,"食品集散层　/　核对货单",65,46,430,56,28,Maroon,TextAlignmentOptions.MidlineLeft);
            Words(paper,$"共 {Pieces} 件　{Footprint()}",462,48,302,50,22,Ink,TextAlignmentOptions.MidlineRight);
            Fill(paper,65,105,694,4,Faded);
            int next=120,index=0;
            int pitch=Math.Min(240,968/rows);
            int size=Math.Min(168,pitch-28);
            foreach(var entry in basket.Skip(basketPage*perSheet).Take(perSheet))
            {
                var g=MarketCatalog.Find(entry.Code)!;
                int center=540+pitch*(2*index++-rows+1)/2;
                DisplayLot(g.Item,g.Units*entry.Lots,center,860,size,true);
                Picture(paper,Icon(g.Item),64,next+2,54,54);
                Words(paper,g.Name,128,next,266,38,22,Ink,TextAlignmentOptions.MidlineLeft);
                string source=Place(g.Place)+(g.Units>1?$"　每箱 {g.Units} 件":"");
                Words(paper,source,128,next+32,266,31,19,Faded,TextAlignmentOptions.MidlineLeft);
                Words(paper,$"{entry.Lots} {Suffix(g)} × {entry.Price}",398,next+1,200,58,22,Ink);
                Words(paper,$"{entry.Lots*entry.Price} ₵",597,next+1,162,58,24,Ink,TextAlignmentOptions.MidlineRight);
                next+=68;
                Fill(paper,65,next-3,694,2,new(159,121,93,122));
            }
            if(sheets>1)
            {
                if(basketPage>0)Key(paper,"上页",70,next+10,106,52,()=>{basketPage--;Redraw();},Slate,21);
                Words(paper,$"{basketPage+1}/{sheets}",176,next+8,90,48,22,Ink);
                if(basketPage+1<sheets)Key(paper,"下页",266,next+10,106,52,()=>{basketPage++;Redraw();},Slate,21);
            }
            else Words(paper,$"第 {day} 天",65,next+10,256,48,23,Faded,TextAlignmentOptions.MidlineLeft);
            Words(paper,$"合计 {Charge} ₵",377,next+8,382,54,28,Maroon,TextAlignmentOptions.MidlineRight);
            string destination=delivery switch {MarketDelivery.Carry=>"现在装入背包",
                MarketDelivery.Shelve=>"现在送到食品仓，放不下再试工作台",
                _=>$"今天付清，第 {day+1} 天早晨送到厨房"};
            Words(paper,destination,65,next+71,696,46,24,Ink,TextAlignmentOptions.MidlineLeft);
            string balance=buyer.Cash<Charge?$"还差 {Charge-buyer.Cash} ₵":$"付款后余 {buyer.Cash-Charge} ₵";
            Words(paper,$"现款 {buyer.Cash} ₵　{balance}",65,next+120,696,44,22,Maroon,TextAlignmentOptions.MidlineLeft);
            Key(paper,"退回修改",66,next+190,258,70,Back,Tin,25);
            Key(paper,"确认付款",356,next+190,396,70,Charge<=buyer.Cash?Checkout:null,Moss,25);
        }
    }
}
#endif
