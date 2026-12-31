using System;
using System.Collections.Generic;

namespace ProbablyStolenCooking.Integration;

[Flags]
internal enum Fixture
{
    None = 0, Worktop = 1, Shelf = 2, Hood = 4, Camera = 8,
    Monitor = 16, SecondStove = 32, Fridge = 64, Sensor1 = 128, Sensor2 = 256, Oven = 512
}

internal enum Facing { Other, Counter, Kitchen }

// Keep the inventory and the actual sale counter owned by the game.
internal sealed class KitchenWall
{
    internal Fixture Installed { get; private set; }
    internal Facing Current { get; private set; } = Facing.Counter;
    internal KitchenWall(Fixture installed = Fixture.None) => Installed = installed;
    internal bool Has(Fixture f) => (Installed & f) == f;
    internal bool CanHeat(int i) => i == 0 || (i == 1 && Has(Fixture.SecondStove));
    internal bool CanMonitor(int i) => CanHeat(i) && (i == 1 || Has(Fixture.Monitor));
    internal bool Advanced(int i) => CanMonitor(i) && Has(i==0 ? Fixture.Sensor1 : Fixture.Sensor2);
    internal bool Supports(Fixture part) => part switch
    {
        Fixture.SecondStove => Has(Fixture.Hood),
        Fixture.Sensor1 => CanMonitor(0),
        Fixture.Sensor2 => CanMonitor(1),
        _ => true
    };
    internal bool TryTurn(Facing target, bool counterAvailable, bool dragging, bool modal)
    {
        if (!counterAvailable || dragging || modal) return false;
        if (!(Current == Facing.Counter && target == Facing.Kitchen ||
              Current == Facing.Kitchen && target == Facing.Counter)) return false;
        Current = target;
        return true;
    }

    // Host commits payment, optional salvage delivery and the new flags together.
    private bool busy;
    internal bool TryInstall(Fixture part, Func<Fixture, bool> commit)
    {
        if (busy || part == Fixture.None || !Enum.IsDefined(typeof(Fixture), part)
            || Has(part) || !Supports(part)) return false;
        busy = true;
        try
        {
            Fixture next = Installed | part;
            if (!commit(next)) return false;
            Installed = next;
            return true;
        }
        finally { busy = false; }
    }

    // Logical item coordinates survive the change of screen origin. The host checks item collisions.
    internal bool Fits(bool shelf, int x, int y, int w, int h)
    {
        int columns = shelf ? (Has(Fixture.Shelf) ? 26 : 0) : Has(Fixture.Worktop) ? 28 : 14;
        int rows = shelf ? 5 : 9;
        return x >= 0 && y >= 0 && w > 0 && h > 0 && x <= columns - w && y <= rows - h;
    }
}

// Top-left coordinates, in logical canvas units. Reserve the lower middle third
// for the original inventory. Validate against its actual rect before opening.
internal readonly struct WallRect
{
    internal readonly int X, Y, W, H;
    internal WallRect(int x,int y,int w,int h) => (X,Y,W,H) = (x,y,w,h);
    internal bool Overlaps(WallRect b) => X < b.X+b.W && b.X < X+W && Y < b.Y+b.H && b.Y < Y+H;
}

internal static class WallPlan
{
    internal static Dictionary<string,WallRect> Build(int width,int height,WallRect inventory)
    {
        if (width < 800 || height < 450 || inventory.X < 0 || inventory.Y < 0 ||
            inventory.W <= 0 || inventory.H <= 0 || inventory.X+inventory.W > width)
            throw new ArgumentOutOfRangeException();
        int split = width/2, top = height/5, bottom = inventory.Y-8;
        int right = Math.Max(split+8, inventory.X+inventory.W+8);
        int column = (width-right-8)/2;
        if (inventory.X < 200 || column < 112 || bottom-top < 192 || height-bottom < 124)
            throw new ArgumentException("Inventory leaves too little room");
        return new Dictionary<string,WallRect>
        {
            ["inventory"] = inventory,
            ["camera"] = new(8,8,68,top-16),
            ["hood"] = new(split,8,width*3/4-split-4,top-16),
            ["fridge"] = new(width*3/4,8,width/4-8,top-16),
            ["shelf"] = new(8,top,split-16,(bottom-top)*3/8-4),
            ["worktop"] = new(8,top+(bottom-top)*3/8,split-16,bottom-top-(bottom-top)*3/8),
            ["shared"] = new(8,bottom+8,inventory.X-16,64),
            ["return"] = new(4,height-44,40,40),
            ["bin"] = new(104,height-46,64,42),
            ["stove1"] = new(right,top,column-4,bottom-top),
            ["stove2"] = new(right+column,top,column-4,bottom-top),
            ["monitor1"] = new(right,bottom+8,column-4,height-bottom-12),
            ["monitor2"] = new(right+column,bottom+8,column-4,height-bottom-12)
        };
    }
}

internal static class Repairs
{
    internal const int FirstNumber = 48127;
    internal static int Phone { get; set; } = FirstNumber;
    internal const int CorePrice = 1500;
    internal const Fixture Known = Fixture.Worktop | Fixture.Shelf | Fixture.Camera |
        Fixture.Hood | Fixture.Monitor | Fixture.SecondStove | Fixture.Fridge | Fixture.Sensor1 | Fixture.Sensor2 | Fixture.Oven;
    // Trial prices, in shop credits. Dismantling with salvage includes packing.
    internal static readonly (Fixture Part, string Title, int Price)[] Catalog =
    {
        (Fixture.Worktop, "补好左半张台面", 160),
        (Fixture.Shelf, "拆走旧机器，清空墙架", 210),
        (Fixture.Hood, "安装抽油烟机、计时器与灶顶厨具挂架", 180),
        (Fixture.Fridge, "安装食物冰箱", 240),
        (Fixture.Oven, "安装固定烤箱", 320),
        (Fixture.Monitor, "修好一号灶显示器", 120),
        (Fixture.Sensor1, "一号灶加装液温和焦化传感器", 145),
        (Fixture.Sensor2, "二号灶加装液温和焦化传感器", 145)
    };
    internal static bool CanBuy(KitchenWall wall, Fixture part, int cash, out int cost, bool salvage = false)
    {
        cost = 0;
        if (wall.Has(part) || !wall.Supports(part) || (salvage && part != Fixture.Shelf)) return false;
        foreach (var entry in Catalog)
            if (entry.Part == part)
            {
                cost = entry.Price + (salvage ? 35 : 0);
                return cost <= cash;
            }
        return false;
    }
}


// Local coordinates on the oven panel. Keep the tracks independent from the door drop target.
internal static class OvenDials
{
    internal static readonly WallRect Heat = new(224,8,120,36);
    internal static readonly WallRect Time = new(224,44,120,36);
    internal static readonly WallRect Power = new(224,82,120,30);
    internal static readonly WallRect Portions = new(224,114,58,30);
    internal static readonly WallRect Plate = new(284,114,60,30);
    internal static int Temperature(int tick) => 80+Math.Min(17,Math.Max(0,tick))*10;
    internal static int Seconds(int tick) => 5+Math.Min(59,Math.Max(0,tick))*5;
    internal static int Next(int current,int pending) => pending>0 ? current : current%4+1;
}

internal sealed class KitchenTimer
{
    internal int Seconds { get; private set; }
    private double deadline;
    internal bool Alarm { get; private set; }
    internal void Advance(double now)
    {
        if (Seconds == 0) return;
        Seconds = Math.Max(0, (int)Math.Ceiling(deadline - now));
        if (Seconds == 0) Alarm = true;
    }
    internal void Adjust(double now)
    {
        // Each press adds 30 seconds, with a final press clearing the timer.
        Advance(now);
        Seconds = Seconds > 270 || Alarm ? 0 : Seconds + 30;
        Alarm = false;
        deadline = now + Seconds;
    }
    // A shared, manually set alarm is independent of each burner's elapsed
    // cooking seconds. A heat-level change is not a new ignition.
    private readonly int[] elapsed = new int[2];
    private readonly bool[] running = new bool[2];
    private string? cached;
    private bool two;
    private int countdown;
    private bool ringing;
    internal int Elapsed(int burner) => elapsed[burner];
    internal bool Running(int burner) => running[burner];
    internal void Observe(int burner, bool lit, bool step = false)
    {
        if (lit != running[burner])
        {
            running[burner] = lit;
            if (lit) elapsed[burner] = 0;
            cached = null;
        }
        if (lit && step && elapsed[burner] < int.MaxValue)
        {
            elapsed[burner]++;
            cached = null;
        }
    }

    private string Readout(int burner)
    {
        int seconds = elapsed[burner];
        string ink = running[burner] ? "#9BE1BE" : "#A8A0A0";
        return $"<color={ink}>K0{burner+1}  {seconds/60:00}:{seconds%60:00}</color>";
    }
    internal string Display(bool second)
    {
        if (cached != null && two == second && countdown == Seconds && ringing == Alarm) return cached;
        two = second;
        countdown = Seconds;
        ringing = Alarm;
        cached = Readout(0);
        if (second) cached += "\n" + Readout(1);
        if (Alarm) cached += "\n<color=#FF9966>到时</color>";
        else if (Seconds > 0) cached += $"\n倒计时 {Seconds/60:00}:{Seconds%60:00}";
        return cached;
    }
    internal void Reset()
    {
        Seconds = 0;
        Alarm = false;
        Array.Clear(elapsed, 0, elapsed.Length);
        Array.Clear(running, 0, running.Length);
        cached = null;
    }
}

internal static class RoomGeometry
{
    // Original room art has vertical seams at 960 and 1344, above the lower cabinets.
    internal const int BenchPanelWidth = 960, CoolerPanelWidth = 384, PanelHeight = 702;
    private const int BenchX = CoolerPanelWidth + 40;
    internal static readonly WallRect Damage = new(BenchX,390,448,288);
    internal static readonly WallRect ShelfFrame = new(BenchX+8,172,880,196);
    internal static readonly WallRect Machine = new(BenchX,176,896,198);
    private const int FridgeX = 974 - BenchPanelWidth;
    internal static readonly WallRect Fridge = new(FridgeX,112,352,568);
    internal static readonly WallRect FridgeInside = new(FridgeX+12,124,328,402);
    internal const int FridgeColumns=10, FridgeRows=11;
    internal static readonly WallRect FridgeDoor = new(FridgeX,112,352,414);
    internal static readonly WallRect OvenBlank = new(FridgeX,526,352,154);
    internal static readonly WallRect FridgeGrid = new(FridgeX+16,164,320,352);
    internal const int BurnerWidth = 280;
    internal const int RailColumns = 17, RailRows = 2;
    internal static readonly WallRect RailFrame = new(1352,208,564,72);
    internal static readonly WallRect CorePickup = new(1712,838,128,96);
    internal static int BurnerX(int i) => 1352 + 284*i;
    internal static Dictionary<string,WallRect> Zones(bool repaired) => new()
    {
        ["worktop"] = new(repaired ? BenchX : BenchX+448,390,repaired ? 896 : 448,288),
        ["shelf"] = new(BenchX+32,182,832,160),
        ["camera"] = new(16,4,104,104),
        ["hood"] = new(1352,16,564,192),
        ["hood_rail"] = new(RailFrame.X+10,RailFrame.Y+4,RailColumns*32,RailRows*32),
        ["fridge"] = Fridge,
        // The artwork starts at 224. The interactive hob starts below the hood rail.
        ["stove1"] = new(BurnerX(0),294,BurnerWidth,410),
        ["stove2"] = new(BurnerX(1),294,BurnerWidth,410),
        ["shared"] = new(40,766,288,96),
        ["inventory"] = new(576,720,768,360),
        ["monitor1"] = new(BurnerX(0),724,BurnerWidth,340),
        ["monitor2"] = new(BurnerX(1),724,BurnerWidth,340),
        ["bin"] = new(210,956,136,112),
        ["return"] = new(80,960,120,100)
    };
}

internal static class RoomAir
{
    internal static float Density(long water,double temperature,bool burnt,bool lid,bool fan)
    {
        double mist=water<=0 ? 0 : Math.Clamp((temperature-65)/35,0,1);
        double intensity=burnt ? .88 : .62*mist;
        return (float)(intensity*(lid ? .32 : 1)*(fan ? .28 : 1));
    }
}

internal readonly struct WallProjection
{
    // Rotate a 1920-wide wall around a vertical hinge. The vanishing point is
    // finite, so the far end is shorter than the near end during the turn.
    private readonly double sine,cosine,hinge;
    internal WallProjection(double facing)
    {
        double angle=(1-Math.Clamp(facing,0,1))*1.38;
        sine=Math.Sin(angle);
        cosine=Math.Cos(angle);
        hinge=-960+1090*sine;
    }
    internal (float X,float Y,float WidthScale,float HeightScale) Project(float x,float y)
    {
        double u=x+960;
        double q=2300/(2300+u*sine);
        return ((float)(hinge+u*cosine*q),(float)(y*q),(float)(cosine*q*q),(float)q);
    }
}
