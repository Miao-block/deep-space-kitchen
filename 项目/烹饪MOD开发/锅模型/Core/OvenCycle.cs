namespace ProbablyStolenCooking.Core;

// The tray uses Pan's serialization and serving code, never its stove or oil path.
public sealed partial class Pan
{
    private OvenBatch ovenEntry;
    internal OvenBatch MeasureTray()=>OvenBatch.Measure(Ingredients[0].CurrentPreparation());
    internal void SetOvenEntry(OvenBatch? entry)
    {
        // An old tray can earn only changes after its first observation.
        ovenEntry=entry is {Valid:true} saved?saved:MeasureTray();
    }
    internal OvenBatch OvenEntry=>ovenEntry;

    public void BakeSecond(int target)=>BakeContact(target,null);

    internal void BakeContact(int target,double? bath)
    {
        if(target<80||target>250 || ingredientCount!=1 || !CanDryHeat)
            throw new InvalidOperationException("需要一件烤料，炉温 80～250°C");
        if(!ovenEntry.Valid || !process.Contains("烘烤"))ovenEntry=MeasureTray();
        Changed();
        process.Add("烘烤");
        BodyTemperatureCelsius=ThermalProfile.Approach(BodyTemperatureCelsius,target,.13,1);
        var food=Ingredients[0];
        // The heat readout is the chamber. A separate bath shields the bottom
        // and sides; it neither moistens the food nor raises the serving value.
        double contact=BodyTemperatureCelsius;
        if(bath.HasValue)
        {
            process.Add("水浴烘烤");
            contact=.25*contact+.75*bath.Value;
        }
        food.Advance(contact,.065,1);
        HeatDough(food,1,baked:true);
    }
    internal void ScoreDryHeat(List<CookingScoreMatch> matches)
    {
        // Current equipment only. Reheated portions carry their history in
        // Contents, not in the current pan's active process flags.
        if(process.Contains("烧烤")&&process.Contains("双面微焦"))
        {
            matches.Add(new CookingScoreMatch("双面微焦",8));
            return;
        }
        if(!process.Contains("烘烤")||ingredientCount!=1||!CanDryHeat)return;
        if(!ovenEntry.Valid)return;
        var batch=MeasureTray();
        if(!batch.Ready)return;
        bool through=ovenEntry.Surface<95 || ovenEntry.Center<95;
        bool golden=ovenEntry.Brown<3 && batch.Brown>=3;
        if(through)
        {
            matches.Add(new CookingScoreMatch("烘烤熟透",6));
            WhippedEgg.Score(Ingredients[0],matches);
        }
        if(golden)matches.Add(new CookingScoreMatch("表面金黄",4));
        if((through || golden) && ovenEntry.Sealed && batch.Sealed)
            matches.Add(new CookingScoreMatch("外皮锁馅",5));
    }
    public void CoolTray(double seconds)
    {
        Changed();
        BodyTemperatureCelsius=ThermalProfile.Approach(BodyTemperatureCelsius,thermal.AmbientCelsius,.04,seconds);
        foreach(var food in Ingredients)
        {
            food.Thermal.RestAt(ThermalProfile.Approach(food.Thermal.TemperatureCelsius,thermal.AmbientCelsius,.015,seconds));
            if(seconds>=3600)HeatDough(food,cooling:true);
        }
    }
}
// A returned plate occupies one tray slot but may contain several different
// pastries. Judge all of them, including the last, irrespective of input order.
public struct OvenBatch
{
    // A value copy also serves as the cycle's JSON snapshot. Presence keeps a
    // missing legacy record distinct from genuine zero-percent raw dough.
    public bool Present {get;set;}
    public bool Filled {get;set;}
    public double Surface {get;set;}
    public double Brown {get;set;}
    public double Center {get;set;}
    public double CoreChar {get;set;}
    public double Integrity {get;set;}
    internal bool Valid=>Present && Surface is >=0 and <=100 && Brown is >=0 and <=100 &&
        Center is >=0 and <=100 && CoreChar is >=0 and <=100 && Integrity is >=0 and <=100;
    public bool Broken=>Filled && Integrity<=20;
    public bool Ready=>Present && Surface>=95 && Brown<25 && !Broken && Center>=95 && CoreChar<25;
    public bool Sealed=>Filled && Integrity>=60;

    public static OvenBatch Measure(IEnumerable<CookedIngredientState> ingredients)
    {
        var batch=new OvenBatch{Surface=100,Center=100,Integrity=100};
        foreach(var p in ingredients)
        {
            if(p.Amount<=0)continue;
            batch.Present=true;
            batch.Surface=Math.Min(batch.Surface,p.Dough?.SkinCook??p.Maturity);
            batch.Brown=Math.Max(batch.Brown,p.Charring);
            if(p.Dough is not {Filled:true} d)continue;
            batch.Filled=true;
            batch.Center=Math.Min(batch.Center,d.FillCook);
            batch.CoreChar=Math.Max(batch.CoreChar,d.FillChar);
            batch.Integrity=Math.Min(batch.Integrity,d.Integrity);
        }
        return batch.Present?batch:default;
    }
}
public sealed partial class OvenCycle
{
    public bool Open { get;set; }
    public bool Running { get;set; }
    public int Target { get;set; }=180;
    public int Seconds { get;set; }=60;
    public int Remaining { get;set; }
    // A slider can briefly cross below the time already baked. Keep that
    // progress even at zero until the player actually starts another cycle.
    public int PausedAt { get;set; }
    public bool ShouldSerializePausedAt()=>PausedAt>0;
    public long Cell { get;set; }
    public int LastNight {get;set;}=-1;
    public int Made {get;set;}=-1;
    public bool Interrupted {get;set;}
    public PanState? Tray {get;set;}
    public OvenBatch? Entry {get;set;}
    // A is the exposed face. B rests on the tray. There is no spit or
    // direct grill contact in the oven, even if this came from a skewer.
    public GrillPiece? Faces {get;set;}
    public bool ShouldSerializeFaces()=>Faces!=null;
    public List<FinishedPortionState> Plates {get;set;}=new();
    public bool Loaded=>Tray!=null||Plates.Count!=0;
    public bool Done=>Loaded && Remaining==0;
    public int Watts=>1+(Target-80)/90;
    public Pan? Read()
    {
        if(Tray==null)return null;
        var pan=Pan.RestoreState(PanKind.StewPot,Tray);
        pan.SetOvenEntry(Entry);
        return pan;
    }
    public bool Set(int heat,int seconds)
    {
        if(Running || Plates.Count>0 || heat<80||heat>250 || seconds<5||seconds>300)return false;
        if(Seconds!=seconds)
        {
            int elapsed=PausedAt>0?PausedAt:Tray!=null && Remaining>0?Seconds-Remaining:0;
            Remaining=Math.Max(0,seconds-elapsed);
            PausedAt=Remaining==0?elapsed:0;
        }
        Target=heat; Seconds=seconds;
        return true;
    }
    public bool Insert(Pan tray,int day)
    {
        if(!Open || Running || Loaded || tray.Kind!=PanKind.StewPot || tray.Ingredients.Count!=1 ||
            !tray.CanDryHeat || !tray.CanFinish)return false;
        var start=tray.MeasureTray();
        var food=tray.Ingredients[0];
        Faces=food.PreviousPreparation.Any(x=>x.Faces!=null)?GrillPiece.Resume(food,false):null;
        Tray=tray.CaptureState();Entry=start;Remaining=Seconds;PausedAt=0;Made=day;Interrupted=false;
        return true;
    }
    public bool Flip()
    {
        if(!Open || Running || Read() is not {} pan)return false;
        var current=Faces??GrillPiece.Resume(pan.Ingredients[0],false);
        pan.GrillAction(true);
        Tray=pan.CaptureState();
        Faces=current.Snapshot(true);
        return true;
    }
    public bool Glaze(Func<Pan,bool> season)
    {
        if(!Open || Running || Read() is not {} pan || !season(pan))return false;
        var current=Faces??GrillPiece.Resume(pan.Ingredients[0],false);
        pan.GrillAction(false);
        Tray=pan.CaptureState();
        current.A.Glazed=true;
        current.A.Wet=Math.Min(15,current.A.Wet+9);
        Faces=current;
        return true;
    }
    public void ToggleDoor()
    {
        // Opening cuts power immediately. Closing never starts a cycle by itself.
        Running=false;
        Open=!Open;
    }
    public bool Start()
    {
        if(Open || Running || Tray==null)return false;
        if(Remaining<=0){Remaining=Seconds;PausedAt=0;}
        Interrupted=false;Running=true;
        return true;
    }
    public bool Step(Func<int,bool> pay)
    {
        if(!Running||Open||Remaining<=0||Read() is not {} pan)return false;
        double? bottom=null;
        int evaporated=0;
        if(BathRaised && BathWater>0)
        {
            // Only committed, powered seconds move the water. Very thin
            // remnants lose contact progressively before they evaporate.
            double air=pan.BodyTemperatureCelsius;
            double volume=(double)BathWater/BathCapacity;
            double nextBath=ThermalProfile.Approach(BathTemperature,air,.05/Math.Max(.2,volume),1);
            if(nextBath>100)
            {
                evaporated=Math.Min(BathWater,(int)Math.Ceiling((nextBath-100)*130*volume));
                nextBath=100;
            }
            bottom=nextBath;
        }
        pan.BakeContact(Target,bottom==null?null:pan.BodyTemperatureCelsius+
            (bottom.Value-pan.BodyTemperatureCelsius)*Math.Min(1,BathWater/20000d));
        var next=pan.CaptureState();
        if(!pay(Watts)){Interrupted=true;Running=false;return false;}
        if(bottom.HasValue)
        {
            ReleaseBathWater(evaporated);
            BathTemperature=BathWater==0?20:bottom.Value;
        }
        if(Faces is {} faces)
        {
            // The tray is exposed to hot air on both sides. Only a brush or
            // an existing face history needs this extra state. Never award
            // grill contact or reset a prior sear when the oven is opened.
            var food=pan.Ingredients[0];
            double heat=pan.BodyTemperatureCelsius;
            faces.A.Heat(heat,.065,food.FoodThermal);
            faces.B.Heat(bottom??20+(heat-20)*.93,.065,food.FoodThermal);
        }
        Tray=next;Entry=pan.OvenEntry;
        if(--Remaining==0)Running=false;
        return true;
    }
    public void Night(int day,Func<int,bool> pay)
    {
        if(LastNight>=day)return;
        LastNight=day;
        while(Running && Step(pay)){}
        Running=false;
        if(Read() is {} pan){pan.CoolTray(3600);Tray=pan.CaptureState();}
        if(Faces!=null)Faces.A.Temperature=Faces.B.Temperature=20;
        BathTemperature=20;
        foreach(var plate in Plates)plate.TemperatureCelsius=20;
    }
    internal static bool WholeNumber(decimal amount,out int pieces)
    {
        // Decimal ratios such as 11 / 4.58 are recurring. Ignore arithmetic
        // residue only, never round a visibly or physically cut piece back up.
        pieces=0;
        if(amount<=0 || amount>int.MaxValue)return false;
        decimal nearest=decimal.Round(amount,0);
        if(nearest<1 || Math.Abs(amount-nearest)>0.000000000000000001m)return false;
        pieces=(int)nearest;
        return true;
    }

    private static int WholePieces(IEnumerable<CookedIngredientState> records)
    {
        int count=0;
        foreach(var p in records)
        {
            if(p.Amount<=0)continue;
            // FinishBatch has already reunited identical records. Distinct
            // fillings, histories or thermal states remain a mixed tray.
            if(count!=0 || p.Dough is not {Filled:true,Broken:false,PiecesPerUnit:>0} d ||
                d.Form is not ("饺子" or "包子" or "汤圆") ||
                d.PiecesPerUnit>1 && p.Amount>int.MaxValue/d.PiecesPerUnit ||
                !WholeNumber(p.Amount*d.PiecesPerUnit,out count))return 0;
        }
        return count;
    }

    public int[]? PortionPlan(int count)=>PortionPlan(count,Read());
    internal int[]? PortionPlan(int count,Pan? pan)
    {
        if(Plates.Count>0)
        {
            var remaining=Plates.Select(plate=>WholePieces(plate.Preparation)).ToArray();
            return remaining.All(n=>n>0)?remaining:null;
        }
        if(count is <1 or >4 || pan==null)return null;
        int total=WholePieces(pan.Ingredients[0].CurrentPreparation());
        if(total<count)return null;
        var plan=new int[count];
        for(int i=0;i<count;i++)plan[i]=new ServingWeight{Pieces=total,Plates=count,Index=i}.Units;
        return plan;
    }

    public FinishedPortion? Plate(int count)
    {
        if(!Open || Running || count is <1 or >4)return null;
        if(Plates.Count==0)
        {
            if(Read() is not {} pan)return null;
            if(Faces!=null)pan.Ingredients[0].PlatedFaces=Faces.Snapshot(false);
            var food=pan.Ingredients[0];
            bool baked=pan.ProcessingHistory.Contains("烘烤");
            var foam=baked && WhippedEgg.BakedName(food) is { } label && pan.MeasureTray().Ready ? label : null;
            string name=pan.DoughDishName()??foam??(baked?Pan.RoastName(food.Name):food.Name);
            var plan=PortionPlan(count,pan);
            var portions=plan!=null && plan[0]!=plan[count-1]
                ? pan.FinishOven(name,count,plan.Sum()) : pan.FinishScored(name,count);
            if(portions.Count!=count)return null;
            Plates=portions.Select(x=>x.CaptureState()).ToList();
            Tray=null;Entry=null;Faces=null;
            // Taking the tray lowers the independent bath. The next batch
            // starts dry until the player raises the bath again.
            BathRaised=false;
        }
        var result=FinishedPortion.RestoreState(Plates[0]).ForServing(false);
        Plates.RemoveAt(0); Remaining=0; PausedAt=0; Interrupted=false;
        return result;
    }
}
