#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string GuildPhoneKey = PrefixKey + "guild_equipment";
    private static object? latestRepairCall;

    private static Dialogue Call(StorePhoneClient contact)
    {
        var source = owner;
        bool SameContact() => ServiceAvailable(source) && ReferenceEquals(source, PlayerStore.Instance)
            && ReferenceEquals(contact, source!.PhoneClientDict[Repairs.Phone]);
        if (!SameContact())
            return new Dialogue().SetText(Service, "系统里没查到你的厨房登记，请先在王尔德人脉网开通深空厨房后再打。");
        var call = latestRepairCall = new object();
        int day = StoreStation.GetDayCounter();
        bool ValidOrder() => ReferenceEquals(call, latestRepairCall) && SameContact() &&
                             day == StoreStation.GetDayCounter();
        if (wall.Has(Fixture.Camera)) CameraEvent("guild_call");

        var available = Repairs.Catalog.Where(e =>
            !wall.Has(e.Part) && wall.Supports(e.Part) && HasFixtureTierAccess(source, e.Part)).ToArray();
#if COOKING_DISABLE_GRAIN_EXCHANGE
        const string completed="目前能做的工程都已完工。";
#else
        const string completed="目前能做的工程都已完工。还可办理退休厨师寄换。";
#endif
        var intro = new Dialogue().SetText(Service, available.Length > 0
            ? "下城区维修站。报价含上门费，今天要做哪项工程？"
            : completed);
        bool used = false;
        const string end = "挂断电话。";
        void HangUp(Dialogue menu) =>
            menu.AddChoice(DirectoryMaster.Item("scrap_metal", true), end, end,
                new Dialogue().SetText("PLAYER", end), null, null);
        Dialogue Section(Dialogue menu, string label, string prompt)
        {
            var player = new Dialogue().SetText("PLAYER", label);
            menu.AddChoice(DirectoryMaster.Item("scrap_metal", true), label, label, player, null, null);
            return player.NextDialogue().SetText(Service, prompt);
        }
        void Order(Dialogue menu, string label, string logName, Func<string> submit)
        {
            var choice = new Dialogue().SetText("PLAYER", label);
            var reply = choice.NextDialogue().SetText(Service, "稍等，我帮你核对。");
            menu.AddChoice(DirectoryMaster.Item("scrap_metal", true), label, label, choice, () =>
            {
                if (used) return;
                used = true;
                string result = ValidOrder() ? submit() : "这张单子过期了，请重新拨号。";
                reply.SetText(Service, result);
                UnityEngine.Debug.Log($"[COOKING_REPAIR] order={logName} result={result}");
            }, null);
        }
        void Offer(Dialogue menu, Fixture part, bool salvage, string label) =>
            Order(menu, label, $"{part} salvage={salvage}", () => Purchase(part, salvage));

        var storage = available.Where(e => e.Part is Fixture.Shelf or Fixture.Fridge or Fixture.Oven).ToArray();
        var sensors = available.Where(e => e.Part is Fixture.Monitor or Fixture.Sensor1 or Fixture.Sensor2).ToArray();
        var basic = available.Where(e => e.Part is Fixture.Worktop or Fixture.Hood).ToArray();
        var fixtures = storage.Length > 0 && basic.Length > 0
            ? Section(intro, "厨房设施", "要修缮台面、排风，还是添置厨房设备？") : intro;
        var roomMenu = storage.Length > 0 ? Section(fixtures, "墙架、冰箱和烤箱", "要装哪一项？") : intro;
        var stoveMenu = sensors.Length > 0 ? Section(intro, "监测屏和传感器", "要装哪一项？") : intro;
        if (basic.Length > 0)
        {
            var counter = Section(fixtures, "台面和排风", "要修哪一项？");
            foreach (var entry in basic)
                Offer(counter, entry.Part, false, $"{entry.Title}　{entry.Price} 信用点");
            HangUp(counter);
        }
        foreach (var entry in storage)
        {
            var menu = roomMenu;
            if (entry.Part == Fixture.Shelf && storage.Length > 1)
                menu = Section(roomMenu, "拆除旧机器并装墙架", "拆下来的废金属需要留在你工作台上吗？");
            Offer(menu, entry.Part, false, $"{entry.Title}　{entry.Price} 信用点");
            if (entry.Part == Fixture.Shelf)
                Offer(menu, entry.Part, true, $"拆机，废金属留在台上　{entry.Price + 35} 信用点");
            if (!ReferenceEquals(menu, roomMenu)) HangUp(menu);
        }
        foreach (var entry in sensors)
            Offer(stoveMenu, entry.Part, false, $"{entry.Title}　{entry.Price} 信用点");
        if (!ReferenceEquals(fixtures, intro)) HangUp(fixtures);
        if (!ReferenceEquals(roomMenu, intro)) HangUp(roomMenu);
        if (!ReferenceEquals(stoveMenu, intro)) HangUp(stoveMenu);

        if (source?.startScenarioId == TestScenario && Boxes.Any(b => source.ModData().ContainsKey(TestPending+b.Key)))
        {
            Order(intro, "补领未送达的测试物资", "test_pending", () =>
            {
                DeliverTestBoxes(source!);
                return Boxes.Any(b => source!.ModData().ContainsKey(TestPending+b.Key))
                    ? "还有物资未送到。请给对应试用箱或储物区腾出空位后再试。"
                    : "请查看吧台下的试用箱。白案箱也可能放在柜台后侧。";
            });
        }
        if (EmporiumEntry.Instance != null && !EmporiumEntry.Instance.HaveItem(ChefManualId))
        {
            Order(intro, "免费补领《深空厨师手册》", "reissue_manual", () =>
            {
                if (EmporiumEntry.Instance == null) return "请稍后重新拨号。";
                if (EmporiumEntry.Instance.HaveItem(ChefManualId)) return "手册已送达，请先查看你的物品。";
                if (!ReadPendingGrants(source!).Contains(ChefManualId))
                    EnqueueCareerGrants(source!, new[] { ChefManualId });
                DeliverPendingCareerItems(source!);
                return ReadPendingGrants(source!).Contains(ChefManualId)
                    ? "柜台和背包都满了，腾出空位后再开门会自动补送过来。"
                    : "已经给你补发了一本《深空厨师手册》，放你柜台或背包里了。";
            });
        }

#if !COOKING_DISABLE_GRAIN_EXCHANGE
        Order(intro,"退休厨师寄换：一瓶纯麦原酒换高度粮食酒","grain_exchange",CookingGameplay.GrainOrder());
#endif
        HangUp(intro);
        return intro;
    }
}
#endif
