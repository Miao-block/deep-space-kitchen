#if COOKING_WALL
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal const string LicenseId = "cooking_guild_permit";
    internal const string PostcardId = "cooking_guild_postcard";
    internal const string ChefManualId = "cooking_chef_manual";
    internal const string DrinkManualId = "cooking_drink_manual";
    internal const string DoughManualId = "cooking_dough_manual";
    internal const string ChefCert1Id = "cooking_chef_cert_1";
    internal const string ChefCert2Id = "cooking_chef_cert_2";
    internal const string ChefCert3Id = "cooking_chef_cert_3";

    private const string LicenseName = "餐饮卫生营业执照（旧版）";
    private const string PostcardName = "下城区维修站明信片";
    private const string ChefManualName = "深空厨师手册";
    private const string DrinkManualName = "深空饮品手册";
    private const string DoughManualName = "深空白案手册";
    private const string BatterGuide = "把单份合成面粉拖到装有≥50 mL 水的搪瓷碗上调糊。";

    private static readonly string[] AllPaperIds =
    {
        LicenseId, PostcardId, ChefManualId, DrinkManualId, DoughManualId, ChefCert1Id, ChefCert2Id, ChefCert3Id
    };

    private static void RegisterGuildPapers(ModItemDirectory directory)
    {
        directory.Add(LicenseId, () => GuildPaper(LicenseId));
        directory.Add(PostcardId, () => GuildPaper(PostcardId));
        directory.Add(ChefManualId, CreateChefManual);
        directory.Add(DrinkManualId, CreateDrinkManual);
        directory.Add(DoughManualId, CreateDoughManual);
        directory.Add(ChefCert1Id, () => CreateChefCert(1));
        directory.Add(ChefCert2Id, () => CreateChefCert(2));
        directory.Add(ChefCert3Id, () => CreateChefCert(3));
    }

    private static GameItem CreateGuideManual(string id, string spriteName, string name,
        string desc, string flavor, Action openAction)
    {
        var book = ItemDirectory.CreateEmptyItem(id);
        book.SetSpriteAndShape("Items/items_misc", spriteName);
        book.SetName(name).SetValue(50);
        book.unitBaseValue = 50L;
        book.onLoaded += loaded =>
        {
            if (loaded.unitBaseValue <= 0)
            {
                loaded.unitBaseValue = 50L;
                loaded.SetValue(50);
            }
        };
        book.shortDescription = desc;
        book.flavorText = flavor;
        book.EnableTag("DOCUMENT");
        book.SetGameItemType("DOCUMENT");
        book.EnableTag("IMPORTANT_TAG", false);
        book.EnableTag("GUIDE_PAPER_TAG", false);
        BookHelper.InitGuide(book);
        book.canActivateSlotItemFunc = (_, _, _) => true;
        book.mayActivateSlotItemFunc = (_, _, _) => true;
        book.onActivateSlotItemFunc = (_, _, _) => openAction();
        return book;
    }

    private static GameItem CreateChefManual() => CreateGuideManual(
        ChefManualId, "book3", ChefManualName,
        "下层区厨师协会编印。附红案炒菜、切配翻炒与真空封装说明。",
        "书页边角沾着一点合成酱油，但每一页都写得清清楚楚。",
        () => OpenGuideBook(ChefManualId, BuildChefManual));

    private static GameItem CreateDrinkManual() => CreateGuideManual(
        DrinkManualId, "book4", DrinkManualName,
        "退休咖啡师整理的饮品指南。涵盖榨汁磨粉、茶饮奶茶、韧棉精滤、预温与封口售卖。",
        "封面留着半圈拿铁杯印，翻开还能闻到淡淡的烘焙咖啡豆味。",
        () => OpenGuideBook(DrinkManualId, BuildDrinkManual));

    private static GameItem CreateDoughManual() => CreateGuideManual(
        DoughManualId, "book5", DoughManualName,
        "空间站白案面点指南。涵盖和面揉面、覆膜醒面、擀皮包馅、蒸笼与固定烤箱工艺。",
        "书脊缝里卡着几粒干小麦粉，记录着从面盆到烤箱的整套白案手艺。",
        () => OpenGuideBook(DoughManualId, BuildDoughManual));

    private static GameItem CreateChefCert(int tier)
    {
        string id = tier switch { 2 => ChefCert2Id, 3 => ChefCert3Id, _ => ChefCert1Id };
        string title = tier switch
        {
            2 => "中级厨师证（II级）",
            3 => "高级厨师证（III级）",
            _ => "初级厨师证（I级）"
        };
        string desc = tier switch
        {
            2 => "摆入展示柜，招揽初、中级食客。有人只收当天的菜，有人要真空打包。",
            3 => "摆进展示柜招揽上层区和进阶下层食客。买下店铺后可争取 IV 级包船引荐，详见顾客群体。",
            _ => "摆入展示柜，招揽初级家常食客。收起所有证照可暂停接单。"
        };
        string flavor = tier switch
        {
            2 => "银蓝边框的协会中级资格证，代表本店已掌握刀工、炖煮与真空封装工艺。",
            3 => "镶金红带的协会特级厨师证，上层区食客看到这块牌子才会专程乘电梯下来。",
            _ => "铜边初级资格证，放进展示柜就相当于挂出了今日接单的招牌。"
        };

        var cert = ItemDirectory.CreateEmptyItem(id);
        cert.SetName(title).SetSpriteAndShapeFromMod(ModEntry.Id, id).SetValue(0);
        cert.shortDescription = desc;
        cert.flavorText = flavor;
        cert.SetGameItemType("DOCUMENT");
        cert.EnableTag("IMPORTANT_TAG", false);
        ShowcaseHelper.InitShowcaseSpecialItem(cert, "FOOD");
        AudioHelper.InitCartonCard(cert);
        cert.canActivateSlotItemFunc = (_, _, _) => true;
        cert.mayActivateSlotItemFunc = (_, _, _) => true;
        cert.onActivateSlotItemFunc = (_, _, _) => OpenChefCertPaper(id, tier, title);
        return cert;
    }

    private static GameItem GuildPaper(string id)
    {
        bool permit = id == LicenseId;
        var paper = ItemDirectory.CreateEmptyItem(id);
        paper.SetName(permit ? LicenseName : PostcardName).SetSpriteAndShapeFromMod(ModEntry.Id, id).SetValue(0);
        paper.shortDescription = permit
            ? "旧版营业执照，摆进展示柜等效于初级厨师证（I级）。"
            : "下城区维修站联络明信片，拨号预约安装监测屏、墙架、冰箱与传感器。";
        paper.flavorText = permit
            ? "盖着下层区厨师协会的公章，可当初级厨师证摆进展示柜使用。"
            : "请拨卡上的号码。维修站可补发《深空厨师手册》，厨具和调料找退休厨师。";
        paper.SetGameItemType("DOCUMENT");
        paper.EnableTag("IMPORTANT_TAG", false);
        if (permit) ShowcaseHelper.InitShowcaseSpecialItem(paper, "FOOD");
        AudioHelper.InitCartonCard(paper);
        paper.canActivateSlotItemFunc = (_, _, _) => true;
        paper.mayActivateSlotItemFunc = (_, _, _) => true;
        paper.onActivateSlotItemFunc = (_, _, _) => OpenGuildPaper(id);
        return paper;
    }

    private static void OpenChefCertPaper(string id, int tier, string title)
    {
        if (ModHelper.IsPaperOpen(ModEntry.Id, id)) return;
        if (PaperBookRegistry.Find(ModEntry.Id, id) == null)
        {
            var data = StationPaper(id, title, card: false);
            var slots = data.pages[0].slots;
            slots["title"] = title;
            slots["body"] = "把本证摆进展示柜，食客就会来点餐。\n收起全部厨师证和旧执照，可暂停接单。\n供货商照常来访。\n\n"
                + (tier switch
                {
                    2 => "本级客人\n下层区家常客和进阶食客。\n下锅前先看主料、口味、包装和忌口。\n\n"
                        + "每周六找退休厨师\n可买炒锅、炖锅、锅盖、搪瓷碗和汤勺。\n另售真空辐照包装机、蒸笼和白案台。\n\n"
                        + "致电维修站\n墙架、食物冰箱和固定烤箱。\n\n"
                        + "新增货源\n进口食品商和黑市食材商。",
                    3 => "本级客人\n上层区食客和进阶下层食客。\n\n"
                        + "每周六找退休厨师\n可买大煮锅、自动揉面机和稀有调料。\n另有宴会食材商登门。\n\n"
                        + "二号灶\n先请维修站改装排风，再找杰克逊博士买灶芯。\n两口灶的传感器都可向维修站订购。"
#if COOKING_DINER
                        + $"\n\n包船引荐\n买店并展示本证，声望 {Dining.CharterRule.Reputation}，获好友引荐。\n给客舱采购员送上至少 {Dining.CharterRule.SampleScore} 分的水果乳饮。\n水果与乳制品各占主料至少 25%。\n成交次日起可到访，试饮当日算起 {Dining.CharterRule.SampleDays} 天有效。"
#endif
                        ,
                    _ => "本级客人\n家常食客。菜要做熟，评分至少 50 分。\n装盘或打包都可以。\n\n"
                        + "开通后厨的次日及每周六\n找退休厨师买平底锅、空盘、菜刀和备菜板。\n另售炒勺、油盐和饮品器材。\n\n"
                        + "致电维修站\n可修补台面、改装排风和一号灶监测屏。\n\n"
                        + "进货\n在展示柜摆上食品灯牌，更容易招来食品商。"
                });
            ModHelper.RegisterPaperBook(ModEntry.Id, data);
        }
        ModHelper.OpenPaper(ModEntry.Id, id);
    }

    private static void OpenGuideBook(string id, Func<PaperBookData> build)
    {
        if (ModHelper.IsPaperOpen(ModEntry.Id, id)) return;
        if (PaperBookRegistry.Find(ModEntry.Id, id) == null)
        {
            ModHelper.RegisterPaperBook(ModEntry.Id, build());
        }
        ModHelper.OpenPaper(ModEntry.Id, id);
    }

    private static PaperBookData CreateManualBook(string id, string bookTitle)
    {
        const float width = 314, height = 402;
        return new PaperBookData
        {
            id = id, title = bookTitle, background = "notebook_manual",
            designWidth = width, designHeight = height, width = 2 * width, height = 2 * height,
            chrome = PaperStarters.DefaultChrome(new Vector2(width, height), 2f,
                close: true, zoom: true, flip: true, pageIndicator: true)
        };
    }

    private static void AddManualText(PaperBookData book, string value, float x, float y, float w, float h, float size,
        bool center = false, string color = "#392D28")
    {
        var elements = book.pages[book.pages.Count - 1].elements;
        elements.Add(new PaperElementData
        {
            type = "text", id = "text_" + elements.Count, text = value,
            x = x, y = y, w = w, h = h, fontSize = size, color = color,
            align = center ? "center" : "left", valign = "middle", wrap = false
        });
    }

    private static void AddManualPage(PaperBookData book, string bookTitle, string pageTitle)
    {
        const string accent = "#73382B";
        var page = new PaperPageData { name = pageTitle };
        book.pages.Add(page);
        AddManualText(book, bookTitle, 31, 22, 252, 19, 14, true);
        AddManualText(book, pageTitle, 31, 42, 252, 16, 11.5f, true, accent);
        page.elements.Add(new PaperElementData
        {
            type = "line", id = "rule", x = 36, x2 = 282, y = 61, y2 = 61,
            thickness = 0.8f, color = accent
        });
    }

    private static void AddManualEntry(PaperBookData book, float y, string sprite, string title, string body, float size = 9.5f)
    {
        const string accent = "#73382B";
        var elements = book.pages[book.pages.Count - 1].elements;
        elements.Add(new PaperElementData
        {
            type = "image", id = "item_" + elements.Count, sprite = ModEntry.Id + ":" + sprite,
            fit = "fit", scale = 1, x = 35, y = y + 5, w = 30, h = 30
        });
        AddManualText(book, title, 73, y, 212, 14, 10.5f, color: accent);
        AddManualText(book, body, 73, y + 14, 212, body.Split('\n').Length * 13, size);
    }

    // Keep each illustration separate from the three regular item icons.
    // A missing optional sprite must not prevent the book from opening.
    private static void GuideDiagram(PaperBookData book, string key)
    {
        var mod = ModLoader.Mods?.Find(m => m.Manifest.ID == ModEntry.Id);
        if (mod == null || !mod.Sprites.TryGetValue(key, out var sprite) || sprite == null) return;
        book.pages[book.pages.Count - 1].elements.Add(new PaperElementData
        {
            type = "image", id = "guide", sprite = ModEntry.Id + ":" + key, fit = "fit", scale = 1,
            x = 37, y = 68, w = 240, h = 82
        });
    }

    private static void GuideTip(PaperBookData book, string text)
    {
        const string ink = "#73382B";
        book.pages[book.pages.Count - 1].elements.Add(new PaperElementData
        {
            type = "line", id = "tip_rule", x = 36, x2 = 282, y = 316, y2 = 316,
            thickness = 0.5f, color = ink
        });
        AddManualText(book, text, 31, 322, 252, 36, 9.5f, true, ink);
    }

    private static PaperBookData BuildDrinkManual()
    {
        const string accent = "#73382B";
        var book = CreateManualBook(DrinkManualId, DrinkManualName);

        AddManualPage(book, DrinkManualName, "饮品设备与耗材");
        AddManualEntry(book, 69, CookingGameplay.JuicerId, "榨汁机",
            "装电池放工作台。1 颗咖啡豆出 4 份粉。\n果蔬榨汁，奶块、藻片和粉虫可干磨。");
        AddManualEntry(book, 115, CookingGameplay.MixerId, "调饮机",
            "左口进液、槽内加配料与调料，选转速调制。\n过滤位可装韧棉织物精滤，右口装杯取液。");
        AddManualEntry(book, 161, CookingGameplay.TemperId, "预温机",
            "冷饮 4–15°C，热饮 55–80°C。\n可先预温空杯，倒杯后核温再封口。");
        AddManualEntry(book, 207, CookingGameplay.PackagerId, "真空辐照包装机",
            "将装好饮料的杯瓶放入封口位正式封口。\n未封口的散装饮品不能交给食客。");
        AddManualEntry(book, 253, CookingGameplay.CupRackId, "杯托、瓶托与芯片",
            "杯 250 mL，瓶 500 mL。点托架取一只，\n拖回空杯瓶收好。杯芯片每次印三只。");
        AddManualText(book, "每周三退休咖啡师来访，供应杯瓶托架、\n饮品设备、茶饮补给箱与韧棉织物。", 31, 315, 254, 34, 9.5f, true);

        AddManualPage(book, DrinkManualName, "榨汁、磨粉与咖啡");
        AddManualEntry(book, 72, CookingGameplay.JuicerId, "第1步：鲜榨与干磨",
            "- 鲜果放入榨汁机取汁，果渣自动落入出渣区。\n- 1 颗咖啡豆干磨出 4 份独立咖啡粉。\n- 装质量模组可提高压榨出汁率。");
        AddManualEntry(book, 139, CookingGameplay.MixerId, "第2步：入液与萃取",
            "- 左口放水或果汁，选量点「倒入槽内」。\n- 每份粉用 100 mL 水，水少只萃取一部分。\n- 常规高速一次调匀，质量模组会影响效果。");
        AddManualText(book, "过滤槽装入韧棉织物，先清空出渣口。过滤会消耗耐久。", 30, 199, 256, 17, 9.2f, true, accent);
        AddManualEntry(book, 224, CookingGameplay.PulpId, "第3步：过滤与风味",
            "- 装好滤材，点「过滤」取回渣或余糖。\n- 未溶调料逐份取，也可补水再调制。\n- 咖啡粉配植脂乳粉做拿铁、配果汁做果咖。");
        AddManualEntry(book, 297, CookingGameplay.DrinkCupId + "_filled", "第4步：控温与封口",
            "- 右口用空杯或空瓶取液，再进预温机调温。\n- 热拿铁/美式 55-80°C，冰饮 4-15°C。\n- 最后送真空辐照包装机正式封口。");

        AddManualPage(book, DrinkManualName, "茶饮、奶茶与鲜果茶");
        AddManualEntry(book, 72, "cooking_black_tea", "茶底萃取",
            "- 水培绿茶、烘焙红茶直接放入调饮机萃取。\n- 55°C 以上萃取记为「热萃」，渣请滤出。\n- 茶类占主料 15% 以上即认定茶饮。");
        AddManualEntry(book, 141, "cooking_milk_powder", "奶茶配方",
            "- 基底：水 + 红茶/绿茶 + 植脂乳粉。\n- 调甜：白糖、糖荚糖浆或甜叶。\n- 预温至热饮 55-80°C 或冷饮 4-15°C。");
        AddManualEntry(book, 210, "cooking_tapioca_pearl", "小料加分",
            "- 珍珠入槽调一批，拖到右杯只加一杯。\n- 左口放咸乳液，选量后拖汤勺到右杯。\n- 拖炒勺拌匀，拌入的奶才算奶茶。");
        AddManualEntry(book, 279, CookingGameplay.DrinkTeaPack, "鲜果茶与果泥",
            "- 基底：水 + 鲜果汁或绞馅机果泥 + 茶叶。\n- 4-15°C 适合冷饮，配比与调匀也计分。\n- 茶饮补给箱右键「激活」拆出整套原料。");

        AddManualPage(book, DrinkManualName, "饮品售卖与食客");
        AddManualText(book, "连杯瓶收购。同客同批满 150 mL 可记一次好评。\n每桌声望只计一次，晋升按量，扣分照常。", 31, 67, 255, 32, 9.5f, true);
        void DrinkTier(float y, string grade, string guests, string need)
        {
            AddManualText(book, grade, 33, y, 76, 40, 10.5f, true, accent);
            AddManualText(book, guests + "\n" + need, 114, y, 170, 42, 9.2f);
            var elements = book.pages[book.pages.Count - 1].elements;
            elements.Add(new PaperElementData
            {
                type = "line", id = "rule_" + elements.Count, x = 36, x2 = 282,
                y = y + 45, y2 = y + 45, thickness = 0.5f, color = accent
            });
        }
        DrinkTier(104, "I-II级\n基础饮客", "管路巡检员　果汁≥0.1%\n夜校讲师　果汁≥1%或奶茶", "拖船领航员　咖啡原料≥25%");
        DrinkTier(158, "II级\n茶饮客", "夜班茶水工 / 前台文员 / 冷链骑手", "茶饮、奶茶与 4-15°C 冰鲜果茶。");
        DrinkTier(212, "III级\n上层客", "外勤舰长 / 客舱采购员", "55–80°C 热饮≥150分 / 水果乳饮");
        AddManualEntry(book, 274, CookingGameplay.TemperId, "IV级包船预约",
            "买店、展示 III 级证、声望 ≥160、好友引荐。\n采购员收 ≥280 分乳饮，水果与乳品各占主料\n≥25%。次日起可约，试饮当日算起 14 天有效。");
        AddManualText(book, "悬停杯瓶看摘要。按住左 Alt 或右 Alt，\n查看评分明细、温度与主料占比。", 32, 338, 252, 22, 9.2f, true, accent);

        AddManualPage(book, DrinkManualName, "封口饮品整瓶回流");
        AddManualEntry(book, 158, CookingGameplay.DrinkBottleId, "1　成品放左口",
            "把封口的饮品拖到调饮机左侧入口。\n先看槽内余量，给整瓶饮品留足空间。");
        AddManualEntry(book, 210, CookingGameplay.MixerId, "2　按「整瓶倒回」拆封",
            "封口饮品一次全部倒回，不能分次加。\n取下留在左口的空瓶，再调整配方。");
        AddManualEntry(book, 262, CookingGameplay.DrinkCupId, "3　右口取液",
            "按「调制」。完成后把空杯瓶放在右口，\n选好量按「装入杯瓶」，再送去封口。");
        GuideTip(book, "容量不足时整瓶保留在左口。\n先从右口取出一些饮料，再按「整瓶倒回」。");
        GuideDiagram(book, "cooking_guide_refill");

        AddManualPage(book, DrinkManualName, "酿酒瓶里的单果与混酿");
        AddManualEntry(book, 158, "cooking_hydro_apple", "1　水培苹果单酿",
            "给原版酿酒瓶加水 749–750 mL。打开瓶子，\n把水培苹果拖到左侧的原材料格。");
        AddManualEntry(book, 210, "cooking_stone_fruit", "2　混酿时加一颗石头果",
            "只留苹果就能单酿。要混酿，再放石头果。\n酵母也放原材料格，可加快发酵。");
        AddManualEntry(book, 262, "cooking_hydro_apple", "3　开酿后看瓶签",
            "点右侧「开始发酵」，瓶签会列出果料。\n酿成水培苹果酒或混酿果酒后可继续陈放。");
        GuideTip(book, "无法开酿时，先检查水量和原材料格。\n只酿苹果酒时，别把石头果放进去。");
        GuideDiagram(book, "cooking_guide_wine");
        return book;
    }

    private static PaperBookData BuildDoughManual()
    {
        const string accent = "#73382B";
        var book = CreateManualBook(DoughManualId, DoughManualName);

        AddManualPage(book, DoughManualName, "白案器具与粉料");
        AddManualEntry(book, 69, "cooking_dough_basin", "和面盆 / 白案台 / 自动揉面机",
            "和面、揉面、醒面、擀皮与包馅的工作站。\n自动揉面机装电池后可自动揉面省力。");
        AddManualEntry(book, 115, "cooking_dough_roller", "擀面杖、刮刀与保鲜膜",
            "擀面杖擀皮，刮刀翻面，厨刀切条。\n点「取用」，工具格放保鲜膜，一卷十张。");
        AddManualEntry(book, 161, "cooking_dough_wheat_flour", "面粉与改良剂",
            "小麦粉、玉米面、大米粉、淀粉、谷朊粉与\n碱面/小苏打，不同配比决定筋度与口感。");
        AddManualEntry(book, 207, CookingGameplay.MincerId, "绞馅机",
            "将肉、菜、果或成品菜绞成肉馅/菜馅/果泥\n（成品菜自动退盘），保留原食材标签。");
        AddManualEntry(book, 253, CookingGameplay.SteamerId, "蒸笼与固定烤箱",
            "面坯可下锅煮/煎、搁炖/煮锅上用蒸笼蒸，\n或送左侧固定烤箱精确控温烘烤。");
        AddManualText(book, "退休厨师与食材商按厨师等级供应白案工具、\n蒸笼与粉料；固定烤箱找维修站安装。", 31, 315, 254, 34, 9.5f, true);

        AddManualPage(book, DoughManualName, "和面、揉面与醒面");
        AddManualEntry(book, 72, "cooking_dough_wheat_flour", "第1步：投粉与加水",
            "- 白案上放粉，1 份小麦粉先试\n  35 mL 水。点「材料」调量，拖瓶加水。\n- 盐、碱面、谷朊粉可调节筋度。");
        AddManualEntry(book, 141, "cooking_dough_bench", "第2步：手势揉面",
            "- 按住干粉往水里推，聚成团后往前压。\n- 把面团收回来，推收几次，表面就光滑了。\n- 也可交由自动揉面机通电处理。");
        AddManualEntry(book, 210, "cooking_dough_film", "第3步：覆膜醒面",
            "- 点「覆膜」静置 180 秒。同盆可再盖。\n- 要发面先加酵母。面团太湿可补粉再揉。");
        AddManualText(book, BatterGuide, 30, 272, 256, 17, 9.2f, true, accent);
        AddManualEntry(book, 298, "cooking_dough_piece", "第4步：切分与出坯",
            "- 揭膜，按「定型」，选份数和形状再制坯。\n- 点「取用」，选份取出。面皮还能放回去。");

        AddManualPage(book, DoughManualName, "擀皮、绞馅与包制");
        AddManualEntry(book, 72, "cooking_dough_roller", "擀皮与切面",
            "- 「取用」装擀面杖，点「擀面」拖动。\n- 装厨刀，点「切割」，横划过单份无馅坯。\n- 装上等离子切割机，选「烙印」划过面皮。");
        AddManualEntry(book, 141, CookingGameplay.MincerId, "准备馅心",
            "- 将生肉、蔬菜、菌类或炒好的菜放进绞馅机。\n- 绞出的肉馅、菜馅、混合馅保留原标签，\n  入锅与包馅都不会被当成残渣扣分。");
        AddManualEntry(book, 210, "cooking_dough_dumpling", "包馅成型",
            "- 定型后点暂存格选馅，选包法，按「包好」。\n- 对折不足 180 mL 为饺子，否则为馅饼。\n- 收口做包子先醒发。米粉超四成可做汤圆。");
        AddManualText(book, "手动包馅时，拖面皮边缘合拢，再沿接缝捏合。\n绞馅机处理杂物时，须另装垃圾搅拌模组。", 31, 292, 254, 36, 9.0f, true, accent);

        AddManualPage(book, DoughManualName, "蒸笼、固定烤箱与售卖");
        AddManualEntry(book, 72, CookingGameplay.SteamerId, "蒸笼蒸制",
            "- 炖锅或煮锅放水揭盖，架蒸笼开火。\n- 把水瓶拖到露出的下锅沿补水。\n- 点笼心看皮和馅心的火候，点笼耳取下。");
        AddManualEntry(book, 145, "cooking_wall_oven_body", "固定烤箱烘烤",
            "- 电池拖到炉门。开门放料，关门定时定温。\n- 按「启动」。开门暂停，点料翻面或刷酱。\n- 点门边关门，再按「续烤」。");
        AddManualText(book, "水浴要先放料，沿外盘加水，拖空水瓶取回余水。", 31, 212, 254, 17, 9.5f, true, accent);
        AddManualEntry(book, 238, CookingGameplay.PlatedFoodId, "装盘、封装与交单",
            "- 备好空盘，烤箱开门后选份数，按「端盘」。\n- 要封装烤好的面点，先装盘再回锅。\n- 把锅或取下的蒸笼放进包装机，按单封装。");
        AddManualText(book, "核对订单的主料、口味和包装。烤箱过夜会结算。", 31, 315, 254, 24, 9.2f, true);
        return book;
    }

    private static PaperBookData BuildChefManual()
    {
        const string ink = "#392D28", accent = "#73382B";
        var book = CreateManualBook(ChefManualId, ChefManualName);
        void Text(string value, float x, float y, float w, float h, float size,
            bool center = false, string color = ink) =>
            AddManualText(book, value, x, y, w, h, size, center, color);
        void Page(string title) => AddManualPage(book, ChefManualName, title);
        void Entry(float y, string sprite, string title, string body, float size = 9.5f) =>
            AddManualEntry(book, y, sprite, title, body, size);

        Page("厨具与设备");
        Entry(69, CookingGameplay.FryingPanId, "平底锅",
            "将锅放上灶，再放入食材和调料。\n把锅拖回工作台，灶火便会熄灭。");
        Entry(113, CookingGameplay.BoardId, "备菜板",
            "先切固体，调料可拖到单份食材上。\n粉末、糊状食物和蛋液不能切。");
        Entry(157, CookingGameplay.SpatulaId, "炒勺",
            "拖到锅身翻炒，按住 Shift 反向翻。\n只有汤汁时也能试拌，看勺背挂汁。");
        Entry(201, CookingGameplay.LidId, "伸缩锅盖",
            "将锅盖拖到灶上的锅上。平底锅、炒锅、\n炖锅和煮锅均可使用。");
        Entry(245, CookingGameplay.LadleId, "汤勺",
            "备好空搪瓷碗，将汤勺拖到锅上盛汤。\n盛菜可拖空盘或有盘的盘架。");
        Entry(289, CookingGameplay.PackagerId, "真空辐照包装机",
            "将整锅菜分份封装。装盘和封装可以\n使用同一锅菜。");
        Text("开通后厨的次日及每周六，可向退休厨师\n购买厨具、调料、榨汁机和调饮机。", 33, 336, 250, 32, 9.5f, true);

        Page("煎淀粉根");
        Entry(72, "cooking_starch_root", "第1步：准备原料",
            "- 备淀粉根、补给箱里的油和盘子架。\n- 整根就能煎，切法见下一页。\n- 煎一根先别加盐，一份盐太咸。");
        Entry(139, CookingGameplay.OilId, "第2步：煎制",
            "- 点右箭头或按 D，平底锅放上一号灶。\n- 把油瓶拖到锅上一次，倒入 20 毫升油。\n- 拖入整根淀粉根，点旋钮开小火。");
        var gauge = book.pages[book.pages.Count - 1].elements;
        gauge.Add(new PaperElementData { type="line", id="cooked", x=36, x2=66, y=200, y2=200, thickness=3, color="#F8C845" });
        gauge.Add(new PaperElementData { type="line", id="browned", x=36, x2=54, y=200, y2=200, thickness=3, color="#A1542C" });
        Text("鼠标移到锅上，黄条越长，菜越熟。", 73, 194, 212, 14, 9.5f);
        Text("褐色表示焦化。回柜台不会关火。", 73, 209, 212, 14, 9.5f);
        Entry(225, CookingGameplay.PlateId, "第3步：装盘",
            "- 黄条满了，把锅拖回工作台熄火。\n- 拖空盘或有盘的盘架到锅上，盛一份。\n- 想回锅，把盘里的菜拖回锅里。");
        Entry(298, CookingGameplay.PlatedFoodId, "第4步：上菜",
            "- 把菜放进左下角的交接盘。\n- 点左箭头或按 A 回柜台，取菜交给食客。\n- 不满 100 分的菜卖给食客会掉声誉。");

        Page("切配、翻炒与真空封装");
        Entry(72, CookingGameplay.BoardId, "第1步：切配",
            "- 备好菜刀，将食材放在备菜板左侧。\n- 选切法，点下方「切一刀」或长按连切。\n- 达标自动换料，松手或移开即停。");
        Entry(139, CookingGameplay.WokId, "第2步：下锅",
            "- 将整块备菜板拖到灶上的炒锅上。\n- 右侧的食材先下锅，其次是中间和左侧。\n- 锅满余料留板。调味后点旋钮开火。");
        Text(BatterGuide, 32, 199, 252, 17, 9.5f, true, accent);
        Entry(225, CookingGameplay.SpatulaId, "第3步：翻炒",
            "- 用炒勺翻动食材，避免锅底烧焦。\n- 将鼠标移到锅上查看熟度和焦化程度。\n- 炒熟后关火，取下炒锅。");
        Entry(298, CookingGameplay.PackagerId, "第4步：封装",
            "- 在工作台上打开包装机，装入电池。\n- 将炒锅拖进左侧锅位，选好份数。\n- 点「封一份」或「全封」。\n- 取出第一份后，便不能再改份数。", 9.2f);

        Page("电烧烤架与穿串");
        Entry(72, CookingGameplay.GrillId, "第1步：摆架",
            "- 将电烧烤架放上台面，装入电池。\n- 普通食材直接放到空烤位。\n- 做烤串时，先在空位放一支烤签。");
        Entry(139, CookingGameplay.SkewerId, "第2步：穿串",
            "- 一支烤签可穿 1 到 4 份食材。\n- 也可先把签拖到食材上，再将整串上架。\n- 点击空签即可取回。");
        Text("普通肉块可从冷架开中火，两面各试 50 秒。", 32, 199, 252, 17, 9.5f, true, accent);
        Entry(225, CookingGameplay.BrushId, "第3步：翻面与刷酱",
            "- 点烤位翻面，拖到空位换位置。\n- 把酱刷拖到调料或酱槽上蘸酱。\n- 再把酱刷拖到烤位，刷在朝上的一面。");
        Entry(298, CookingGameplay.PlateId, "第4步：取餐",
            "- 将空盘拖到烤位，装盘时会退回烤签。\n- 给盘装菜和退回的烤签留出空位。\n- 烤完记得关火。");

        Page("后厨设施");
        Text("后厨开通时，右半边工作台可用。\n如需修理左半边，请拨维修站电话 " + Repairs.Phone + "。", 31, 67, 255, 30, 9.5f, true);
        Entry(105, "cooking_wall_camera", "摄像头",
            "摄像头免费提供。它没接网，正跟着你\n学做菜。偶尔会对你的手艺说上两句。");
        Entry(162, "cooking_wall_hood", "抽油烟机",
            "左侧开关控制排风。点右侧的计时器，\n每次增加 30 秒，超过 5 分钟归零。");
        Entry(219, "cooking_wall_monitor", "灶台监测屏",
            "修屏后能看锅温、预估评分和水油余量。\n另装传感器看液温，焦化也会提前预警。");
        Text("注意：计时器响起后，仍须自行关火。", 32, 269, 252, 17, 9.5f, true, accent);
        Entry(299, "cooking_wall_second", "二号灶",
            "先请维修站改装排风，再将空灶芯拖到\n二号灶位。两口灶的火力可分别调节。");

        Page("厨师证与点餐");
        Text("将厨师证放进展示柜即可招揽食客。\n收起证件可暂停接单，供货商仍会来访。", 31, 67, 255, 30, 9.5f, true);
        void Grade(float y, string certificate, string diners, string condition)
        {
            Text(certificate, 33, y, 81, 40, 10.5f, true, accent);
            Text(diners + "\n" + condition, 119, y, 166, 40, 9.5f);
            var elements = book.pages[book.pages.Count - 1].elements;
            elements.Add(new PaperElementData {
                type = "line", id = "rule_" + elements.Count, x = 36, x2 = 282,
                y = y + 44, y2 = y + 44, thickness = 0.5f, color = accent
            });
        }
        Grade(102, "初级厨师证", "家常食客（至少 50 分）", "不挑主料和口味，装盘打包均可。");
        Grade(155, "中级厨师证", "进阶食客", "指定主料的占比至少为 25%。");
        Grade(208, "高级厨师证", "上层区食客（至少 95 分）", "买店后可请客舱采购员引荐。");
        Entry(274, CookingGameplay.PackagedFoodId, "交货",
            "在后厨上方查看订单，悬停成品查看评分。\n纯调料不能当菜出售，菜里也不能有杂物。");
        Text("卖出菜品可积累考核进度。达到要求后，\n厨师协会会派人上门办理新证。", 32, 330, 252, 32, 9.5f, true);

        Page("分开取汤和菜");
        Entry(158, CookingGameplay.LadleId, "1　揭盖舀汤",
            "备空搪瓷碗，揭盖后拖汤勺到锅上。\n滚轮调量，Alt 加滚轮换碗，最多 400 mL。");
        Entry(210, CookingGameplay.BowlId, "2　提锅倒汤",
            "提锅拖到碗上倒汤，空碗可先挂韧棉滤汤。\n把盛汤的碗拖回锅上，用滚轮调量。");
        Entry(262, CookingGameplay.PlateId, "3　空盘取菜",
            "汤勺只舀汤，菜仍留在锅里。\n汤量合适后，把空盘拖到锅上装菜。");
        GuideTip(book, "只想取一份菜，拖空碗到锅内那一行。\n取回滤渣和韧棉，请打开碗上的取用格。");
        GuideDiagram(book, "cooking_guide_soup");

        Page("冷拼托盘的六格摆法");
        Entry(158, CookingGameplay.ColdTrayId, "1　摆好两排食材",
            "把食材拖入左边的六格，每排三格。\n上排在盘子上方，装盘前能取回、换位。");
        Entry(210, "cooking_vinegar", "2　调味和放盘",
            "调料或一碗油醋汁放在「调味」格。\n把空盘拖到右边的「餐盘」格。");
        Entry(262, CookingGameplay.PlatedFoodId, "3　按「装盘」",
            "从右边的「餐盘」格取走成品。\n原来装熟菜的盘子会退回对应的食材格。");
        GuideTip(book, "冷盘放回右格，拖动换位，点整苹果或酸梨做果舟。\n冷藏定型的布丁放案板上，备空盘逐块切下。");
        GuideDiagram(book, "cooking_guide_cold");
        return book;
    }

    private static void OpenGuildPaper(string id)
    {
        if (ModHelper.IsPaperOpen(ModEntry.Id, id)) return;
        if (PaperBookRegistry.Find(ModEntry.Id, id) == null)
        {
            bool permit = id == LicenseId;
            var data = permit ? StationPaper(id, LicenseName, card: false)
                : ContactCard(id, Service, Repairs.Phone, true);
            if (permit)
            {
                var slots = data.pages[0].slots;
                slots["title"] = LicenseName;
                slots["body"] = "摆进展示柜，可当初级厨师证（I级）使用。\n\n"
                    + "晋升进度可在「顾客群体」查看。\n协会登门时可办证、暂缓一周或永久谢绝。\n\n下层区厨师协会　核发";
            }
            ModHelper.RegisterPaperBook(ModEntry.Id, data);
        }
        ModHelper.OpenPaper(ModEntry.Id, id);
    }

    private static void CloseGuildPapers()
    {
        foreach (var id in AllPaperIds)
        {
            if (ModHelper.IsPaperOpen(ModEntry.Id, id)) ModHelper.ClosePaper(ModEntry.Id, id);
            PaperBookRegistry.Unregister(PaperBookRegistry.FullId(ModEntry.Id, id));
        }
    }

    private static string PaperReceipt(string id) => PrefixKey + id + ".issued";

    private static bool DeliverGuildPapers(PlayerStore store)
    {
        DeliverPendingCareerItems(store);
        return ReadPendingGrants(store).Count == 0;
    }
}
#endif
