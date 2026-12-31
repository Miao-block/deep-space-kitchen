#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Each route carries two manifests. Keep introductions paired with actual stock.
    private sealed class Route
    {
        internal readonly string Key, Name, Intro;
        internal readonly (string Line, string[] Items)[] Loads;
        internal Route(string key, string name, string intro, params (string Line, string[] Items)[] loads)
        {
            Key = key; Name = name; Intro = intro; Loads = loads;
        }
    }

    // Anchors for selecting stock only. The food catalogue still owns the
    // recipe, flavour, cost and sale value of each ingredient.
    private static class SupplyGrade
    {
        internal const string LifeSupport = "cooking_space_paste";
        internal const string LowerDistrict = "cooking_synthetic_flour";
        internal const string UpperDistrict = "cooking_meat_fungus";
        internal const string PremiumImport = PearShipment.Fruit;
        internal const string DistantImport = "cooking_earth_apple";
    }

    private static readonly Route[] Routes =
    {
        new("ration", "达夫雷食品公司供货商", "你好，我是达夫雷食品公司的供货商。听说你这儿也在做餐饮？",
            ("今天带来一批常规配给食材和厨用补给箱，都是标准货，价格很实惠。",
                new[]{"cooking_dough_basin","cooking_dough_corn_flour","cooking_dough_roller","cooking_dough_film","wine_yeast","cooking_meat_brick","cooking_starch_root",SupplyGrade.LowerDistrict,BasicPantryPackId,SupplyGrade.LifeSupport,"cooking_vat_egg","cooking_dry_noodle","cooking_kelp_oil","cooking_cucumber","cooking_leaf_cabbage","cooking_milk_block"}),
            ("这批是跟食物银行同渠道的口粮和基础调料箱，你要的话可以直接批给你。",
                new[]{"cooking_dough_scraper","cooking_dough_corn_starch","cooking_dough_soda","cooking_dough_starch","cooking_dough_alkali","cooking_dough_film","cooking_snack_bean","cooking_starch_root",SupplyGrade.LowerDistrict,BasicPantryPackId,"cooking_blood_tofu","cooking_rice_cake","cooking_vat_fillet","cooking_synthetic_animal_oil","cooking_malt_grain","cooking_ration_ham"})),
        new("import", "上层区进口食品商人", "你好，我专门给上层区商场供应进口食材。",
            ("农业站刚运来一批新鲜货和风味油料箱，看看你后厨用不用得上。",
                new[]{"cooking_dough_bench","cooking_dough_wheat_flour","cooking_dough_gluten","cooking_sugar_pod","cooking_hot_grain",SupplyGrade.UpperDistrict,FinePantryPackId,"cooking_pepper_mix","cooking_red_tomato","cooking_stone_fruit","cooking_fungus_oil",SupplyGrade.PremiumImport}),
            ("这批在上层区刚下架换季，品质完全没问题，便宜点转给你。",
                new[]{SteamerId,LidId,"cooking_dough_rice_flour","cooking_dough_wheat_flour","cooking_acid_grass","cooking_fermented_solids","cooking_space_yogurt","cooking_pectin_jam","cooking_soy","cooking_pickled_leaf","cooking_bean_curd","cooking_potassium_salt","cooking_purple_lettuce"})),
        new("salvage", "拾荒者伽瑞奥", "嘿，老板！我又弄到一批能吃的东西，快来看看有没有用得上的！",
            ("这回翻出来不少肉砖和合成料，便宜卖你！",
                new[]{"cooking_dough_metal_dust","cooking_meat_brick","cooking_hull_moss","cooking_gutter_fish_feed","cooking_residue_paste","cooking_rotten_paste","cooking_toasted_grub"}),
            ("瞧，连空盘子我都给你带回来了，顺手挑挑看吧！",
                new[]{PlateId,"cooking_spoiled_nutrifruit","cooking_spoiled_paste","cooking_fish_offal","cooking_rot","cooking_fish_frame","cooking_algae_sheet"})),
        new("banquet", "上层区宴会供货商", "你好，我负责给上层区私人宴会采购高端食材，今天多余出一批好货。",
            ("都是难得一见的天然食材，包括真苹果、松露、风味油料精品箱和原装地球可乐，看看要不要收。",
                new[]{"cooking_dough_kneader","cooking_dough_wheat_flour",SupplyGrade.DistantImport,"cooking_star_truffle","cooking_earth_egg","cooking_earth_potato",FinePantryPackId,EarthColaId}),
            ("今天带了些给贵宾准备的稀有食材，价格不低，但做出来的菜很值钱。",
                new[]{"cooking_memory_jelly","cooking_crystal_honey_ant","cooking_earth_steak",FinePantryPackId,"cooking_earth_chicken",SupplyGrade.PremiumImport})),
        new("cartel", "黑市食材接头人", "听说你这儿什么食材都收，不问来路，对吧？",
            ("刚弄到一批矿区流出来的猛料和梦系原料，要就赶紧拿。",
                new[]{"cooking_stimulant_pepper","cooking_dream_moss","cooking_dream_fruit","cooking_radioactive_salt"}),
            ("这批货来路不太干净，不过东西都是好东西，价格好商量。",
                new[]{"cooking_fermented_dream_cap","cooking_dream_fruit","cooking_dream_moss","cooking_stolen_paste"}))
    };

    internal const string MortuaryCargoId = "cooking_human_corpse";

    // These are SpriteDict scene keys, not atlas filenames. Leave native factory
    // rolls in place and only pin the appearance of our recurring cast.
    internal static bool SetKitchenPortrait(StoreClient client, string role)
    {
        string? key = role switch
        {
            "iron_smelter" => "maleEng5",
            "jelly_fisher" => "maleLower1",
            "pudding_commuter" => "femaleLower11",
            // No fully masked engineer in the native set. Keep the factory
            // portrait for iron_guest when the optional artwork is absent.
            "ration" => "maleLower9",
            "import" => "femaleUpper3",
            "salvage" => "maleScav11",
            "banquet" => "maleUpper2",
            "cartel" => "maleBM2",

            "shift" => "maleLower5",
            "tour" => "femaleUpper13",
            "lift" => "maleEng1",
            "critic" => "maleLower3",
            "inspection" => "femaleLower1",
            "release" => "maleLower11",
            "nurse" => "femaleMed1",
            "filter" => "femaleLower2",
            "bank" => "maleLower8",
            "cook" => "maleChef2",
            "bar" => "femaleLower10",
            "mine" => "maleLower10",
            "lamp" => "femaleEng1",
            "tailor" => "femaleLower6",
            "wire" => "femaleLower5",
            "porter" => "femaleLower14",
            "tank" => "maleFarmer2",
            "hydro" => "femaleFarmer2",
            "editor" => "maleUpper9",
            "joint" => "maleEng2",
            "shuttle" => "femaleLower3",
            "archivist" => "femaleUpper13",
            "laundry" => "femaleLower8",
            "wedding" => "femaleUpper10",
            "beam" => "maleEng2",
            "ferry" => "maleLower2",
            "refinery" => "femaleSci2",
            _ => null
        };
        if (key == null) return false;
        var atlas = SpriteDict.Instance;
        bool available = atlas != null && atlas.spriteDictionary != null
            && atlas.spriteDictionary.TryGetValue(key, out var sprite) && sprite != null;
        if (available) client.spriteName = key;
        log?.Log($"[COOKING_PORTRAIT] role={role} sprite={client.spriteName} expected={key} fixed={available}");
        return available;
    }

    internal static void AddTrader(StoreClientManager manager)
    {
        var plan = ForOpening(manager);
        int manifest = plan.Trader;
        int day=Math.Max(1,StoreStation.GetDayCounter());
#if COOKING_PLAYTEST && COOKING_DINER
        bool preview = nextRoute >= 0 && PreviewCurrent;
        manifest = TakePreview(ref nextRoute,manifest);
#else
        const bool preview=false;
#endif
        if (manifest<0 || manager.clientStack.Any(c=>c.sourceModId==ModEntry.Id &&
            c.identifier?.StartsWith(ModEntry.Id+".supplier.",StringComparison.Ordinal)==true)) return;
        Route route = Routes[manifest % Routes.Length];
        int batch = manifest / Routes.Length % route.Loads.Length;
        var load = route.Loads[batch];
        int pearStamp = PearShipment.Stamp(PearShipment.Fruit,route.Key,batch,day);
        if (pearStamp != 0 && load.Items.Contains(PearShipment.Fruit) && DirectoryMaster.Has<GameItem>(PearShipment.Fruit))
            load = (load.Line + (pearStamp > 0
                ? "\n这批温室酸梨搭冷船来的，留到明晚也能鲜切。"
                : "\n温室酸梨熟透了，七折给你，鲜切就趁今晚。"), load.Items);
        // Never mutate the shared manifest. Existing goods are offered first
        // so the optional oversize parcel cannot displace an ordinary item.
        if (route.Key == "salvage" && !preview && HasMortuaryShipment())
            load = (load.Line + "\n对了老板，顺手还捡了个大黑袋子，单独算价！",
                load.Items.Concat(new[] { MortuaryCargoId }).ToArray());
        // Native factories finalize the client, including faction-specific
        // actions. Only the actual scavenger may inherit SCAV and its actions.
        bool citizen = route.Key is "ration" or "import" or "banquet";
        var seller = route.Key switch
        {
            "cartel" => StoreClientListSupplier.CreateThiefFoodSeller(),
            "salvage" => StoreClientListSupplier.CreateScavFoodSeller(),
            _ => new StoreClient()
        };
        seller.identifier = ModEntry.Id + ".supplier." + route.Key;
        seller.displayName = route.Name;
        ModHelper.SetClientSource(seller, ModEntry.Id);
        seller.mainDialogue = new Dialogue();
        if (citizen)
        {
            if (route.Key == "ration")
            {
                StoreClientFactionSetup.InitLowerLevelCitizen(seller);
                seller.spriteName = SpriteDict.GetRandomLowerLevelSpriteName();
            }
            else
            {
                StoreClientFactionSetup.InitUpperLevelCitizen(seller);
                seller.spriteName = SpriteDict.GetRandomUpperSpriteName();
            }
            seller.clientIntent = StoreClient.ClientIntent.SELL;
            seller.SetWholesale(RNG.GetRandomInt(15,25));
            seller.AddBasicDialog();
        }
        seller.acceptDealDialogue?.SetText(route.Name,route.Key switch
        {
            "ration"=>"合作愉快，单子我签好了，下回再来。",
            "import"=>"成交，感谢惠顾，有需要再联系。",
            "salvage"=>"痛快！下次翻到好货我第一时间给你送来！",
            "banquet"=>"交易完成，祝你生意兴隆。",
            _=>"数没错。走了，别往外说。"
        });
        bool stocked = false;
        var owner = PlayerStore.Instance;
        var extra=preview?null:NewsFor(owner,day,WallPreview.KitchenTier(owner),plan);
        bool Active() => PlayerStore.HasInstance && ReferenceEquals(owner, PlayerStore.Instance) &&
            ReferenceEquals(AtCounter(), seller) && !seller.isBusinessComplete &&
            seller.identifier==ModEntry.Id+".supplier."+route.Key &&
            day==Math.Max(1,StoreStation.GetDayCounter()) &&
            (preview||WallPreview.KitchenTier(owner)>=RouteTier(route.Key));
        var offer = seller.mainDialogue.SetText(route.Name, route.Intro).NextDialogue().SetText(route.Name, load.Line);
        if(!preview)ReserveAtCounter(owner,seller,route,offer,load.Items,day,()=>!stocked&&Active());
#if COOKING_DINER
        // The UI checks for another page before it runs offer's delayed end
        // action. Attach messages now and acknowledge only after stocking.
        if(!preview&&route.Key=="cartel")
        {
            SendSupperNews(owner,seller,offer,day,()=>stocked&&Active());
            OpenCartel(owner,seller,offer,day,()=>stocked&&Active());
        }
#endif
        offer.SetEndAction(() =>
        {
            if (stocked || !Active()) return;
            stocked = true;
            var order=preview?null:DueReservation(owner,route.Key,day,WallPreview.KitchenTier(owner));
            var stock=load.Items.ToList();
            if(order!=null)
            {
                stock.Remove(order.Item);
                stock.Insert(0,order.Item);
            }
            AddEventGood(owner,seller,day,plan,extra,stock);
            var withheld = new List<string>();
            foreach (var id in stock)
            {
                // A native item factory can dispatch other mods' callbacks.
                // Never transfer the remaining order to a different customer.
                if (!Active()) return;
                try
                {
                    var placement=PlaceGoods(owner,seller,id,Active,out var item,id==PearShipment.Fruit?pearStamp:0);
                    if(!Active())return;
#if COOKING_DINER
                    if(placement!=StockPlacement.Missing&&item!=null&&cartelStock.TryGetValue(seller,out var supply))
                        supply.Goods.Add(item);
#endif
                    if(order!=null&&id==order.Item)
                        FollowReservation(owner,seller,order,offer,placement,item,Active);
                    if(placement!=StockPlacement.Missing)continue;
                }
                catch (Exception ex)
                {
                    // A broken definition must not strand the seller mid-intro.
                    // The item may already exist, so don't retry the request.
                    log?.Log($"[COOKING_TRADER] route={route.Key} item={id} failure={ex.GetType().Name}");
                }
                withheld.Add(id);
            }
            if (!Active()) return;
            // Native paging can hold a whole load off the counter. Only
            // suppress an empty wholesale UI when both counters AND pages
            // have no goods. Stay in the existing conversation.
            if (withheld.Count == stock.Count && !StoreClientInstance.IsCurrentClientStillHaveThingToSell())
            {
                seller.isOfferWholesale = false;
                if (offer.nextDialogue == null || route.Key=="cartel")
                {
                    var tail=offer;
                    while(tail.nextDialogue!=null)tail=tail.nextDialogue;
                    tail.NextDialogue().SetText(route.Name, route.Key switch
                    {
                        "ration" => "柜台放不下货，今天就算了，按一下铃送我走吧。",
                        "import" => "看来今天不太方便摆货，劳驾按一下铃，我先走了。",
                        "salvage" => "哎呀，你这柜台太满放不下啦！按个铃吧，我先去别处转转。",
                        "banquet" => "既然没空位摆货，我就先带回去了，请按铃吧。",
                        _ => "没地方放货，算了，按铃。"
                    });
                }
            }
            seller.OnIntroduced();
            log?.Log($"[COOKING_TRADER] introduced={route.Key} placed={stock.Count-withheld.Count}/{stock.Count} withheld={string.Join(",",withheld)} requested={string.Join(",",stock)}");
        });
        if (citizen) seller.CompleteClientCreation(false);
        SetKitchenPortrait(seller, route.Key);
        manager.TryAddClient(seller, true);
        log?.Log($"[COOKING_TRADER] {route.Key} queued={manager.clientStack.Contains(seller)}");
    }
}
#endif
