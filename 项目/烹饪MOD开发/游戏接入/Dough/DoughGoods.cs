#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string MetalDustId="cooking_dough_metal_dust";
    private static void RegisterDoughGoods(ModItemDirectory directory)
    {
        // Bench, basin and kneader each own their station and physical inventory.
        void Station(string suffix, string name, string hint, long value, bool advanced, bool automatic)
        {
            var id = "cooking_dough_" + suffix;
            directory.Add(id, () =>
            {
                var item = MakeTool(id, name, hint).SetValue(value);
                AttachDoughStation(item, advanced, automatic);
                return item;
            });
        }

        void Supply(string suffix, string name, string hint, long value, bool ingredient = false)
        {
            var id = "cooking_dough_" + suffix;
            directory.Add(id, () =>
            {
                if(suffix=="film")
                {
                    var roll=MakeTool(id,name,hint).SetValue(value).SetStack(1);
                    FilmLabel(roll);
                    roll.onLoaded+=FilmLabel;
                    return roll;
                }
                if(!ingredient)return MakeTool(id,name,hint).SetValue(value);
                var item=MakeFood(id,name,hint,id,value);
                // All flour portions measure 100 mL. Gluten is a 10 mL supplement.
                int basis=PantryFoods[FlourId].Calories;
                int kcal=suffix switch
                {
                    "wheat_flour" or "rice_flour" or "starch" or "corn_flour" or "corn_starch"=>basis,
                    "gluten"=>(basis+5)/10,
                    _=>0
                };
                if(kcal>0)
                {
                    void RestoreEnergy(GameItem stock)
                    {
                        if(stock.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG)<=0)
                            stock.ModifyTag(FoodItemHelper.CALORIE_VALUE_TAG,t=>t.Enable().SetInt(kcal),false);
                    }
                    RestoreEnergy(item);
                    item.onLoaded+=RestoreEnergy;
                }
                return item;
            });
        }

        Station("basin", "和面盆", "把粉和水放进材料栏。手可以洗，盆也可以，水另买。", 24, false, false);
        Station("bench", "专业白案台", "无需供电即可查看面团读数。工具放在手边，馅料单独放。", 180, true, false);
        Station("kneader", "自动揉面机", "随时查看读数。装好电池即可自动揉面，最后几下仍得自己来。", 360, true, true);
        Supply("roller", "擀面杖", "放入白案工具栏，把面团擀开。", 12);
        Supply("scraper", "面团刮刀", "翻面、折叠，把黏在案上的面刮起来。", 9);
        Supply("film", "保鲜膜", "每卷十张，揭膜后可盖回。", 4);
        Supply("alkali", "食用碱", "和面用的碱。包装上特意画了碗，省得又被送去洗管道。", 4, true);
        Supply("soda", "小苏打", "膨松用。面团能鼓起来，分量不会跟着涨。", 4, true);
        Supply("gluten", "谷朊粉", "小麦蛋白粉。和面时用来补筋。", 8, true);
        Supply("starch", "淀粉", "细白粉末。适合调进面团。", 5, true);
        Supply("rice_flour", "大米粉", "磨得很细的米粉，做米食用。", 9, true);
        Supply("wheat_flour", "小麦粉", "水培小麦磨的。下层区有些人只在包装上见过麦子。", 24, true);
        Supply("corn_flour","玉米面","黄灿灿的玉米面。和水拌匀再下锅。",10,true);
        Supply("corn_starch","玉米淀粉","吸水后更黏，揉不出小麦粉的筋道。",6,true);
        directory.Add(MetalDustId,()=>MakeTool(MetalDustId,"金属粉尘","从回收车间的集尘器里倒出来的。不是面粉。")
            .SetValue(2).SetStack(1));
        const string piece = "cooking_dough_piece";
        directory.Add(piece, () =>
        {
            var item = MakeFood(piece, "面团", "白案出品。可放回白案继续加工。", piece).SetStack(1);
            item.onLoaded += RestoreDoughPiece;
            return item;
        });
    }
}
#endif
