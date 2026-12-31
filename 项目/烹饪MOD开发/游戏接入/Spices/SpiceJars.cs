#if COOKING_WALL
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static readonly ConditionalWeakTable<GameItem,GameGridInventory> spiceJars = new();
    private static readonly ConditionalWeakTable<GameGridInventory,Action> jarRefresh = new();
    private static void RegisterSpices(ModItemDirectory directory)
    {
        for (int i = 0; i < BottleLook.JarIds.Length; i++)
        {
            int style = i;
            directory.Add(BottleLook.JarIds[i], () => MakeJar(style));
        }
    }

    private static GameItem MakeJar(int style)
    {
        var jar = MakeTool(BottleLook.JarIds[style], BottleLook.Names[style], "每次撒一份，最多装五包。").SetValue(8);
        // One vertical column per package, including opened bottles.
        var stock = new GameGridInventory(BottleLook.Max,2) { identifier = ModEntry.Id + ".spices" };
        spiceJars.Add(jar,stock);
        bool Fits(GameItem incoming) => incoming != null && incoming.identifier != null &&
            incoming.identifier.StartsWith("cooking_",StringComparison.Ordinal) && IsSeasoning(incoming) &&
            GeneralHelper.IsItemEffectivelyOwned(incoming) && GeneralHelper.IsItemEffectivelyOwned(jar) &&
            stock.childItems.Count < BottleLook.Max &&
            stock.childItems.All(other=>other.identifier==incoming.identifier);
        void Refresh()
        {
            var items = stock.childItems;
            var first = items.FirstOrDefault();
            int n = items.Count;
            int uses = items.Sum(SpiceLeft);
            int capacity = BottleLook.Max * (first != null && IsSpicePack(first.identifier) ? SpiceUses : 1);
            BottleSprite(jar,BottleLook.Key(BottleLook.JarStyle(style,jar.shape.height),BottleLook.Spice(first?.identifier),BottleLook.Band(uses,capacity)));
            string fill=first==null ? "空瓶" : first.name;
            string title=$"{BottleLook.Names[style]} · {fill} {n}/{BottleLook.Max}";
            jar.SetName(title);
            jar.shortDescription = $"剩余 {uses} 次。可装五包同种调料。把瓶子拖到锅上，每次撒一份。";
            jar.contentWindow?.SetTitle($"{CookingUi.Compact(fill,7)} {n}/{BottleLook.Max}");
        }
        jarRefresh.Add(stock, Refresh);
        stock.mayInventoryAddItemFunc = (incoming,_) => Fits(incoming);
        stock.maxSlotAmountItemFunc = (_,_,_) => 1;
        stock.maxSlotAddItemFunc = (incoming,_,_) => Fits(incoming) ? 1 : 0;
        stock.onSlotAddItemLateFunc = (_,_,_) => Refresh();
        stock.onSlotRemoveItemLateFunc = (_,_,_) => Refresh();
        jar.mayItemTargetThisFunc = (incoming,_) => Fits(incoming) && incoming.unitCount==1;
        jar.canItemTargetThisFunc = jar.mayItemTargetThisFunc;
        jar.onItemTargetThisFunc = (incoming,_) =>
        {
            if (Fits(incoming) && incoming.unitCount == 1) MoveItem(incoming,stock);
        };
        var window = MachineHelper.CreateMachineryWindow(true,
            MachineHelper.Panel("同种调料",stock,"cooking_jar",true).SetMinWidth(116));
        jar.SetContentWindow(window);
        jar.onLoaded += _ => Refresh();
        Refresh();
        return jar;
    }

    private static bool JarDose(GameGridInventory stock,out GameItem? dose)
    {
        dose=stock.childItems.FirstOrDefault();
        return dose!=null && dose.unitCount==1 && ReferenceEquals(dose.parentInventory,stock) &&
            IsSeasoning(dose) && !stock.IsRemoveLocked();
    }

}
#endif
