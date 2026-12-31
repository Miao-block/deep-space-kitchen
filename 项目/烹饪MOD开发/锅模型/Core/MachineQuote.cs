namespace ProbablyStolenCooking.Core;

public static class MachineQuote
{
    public static (long Volume,int Wear) Filter(long available,double minimumPassing,int quantum,int wearPerQuantum)
    {
        if (available<=0 || !(minimumPassing>=0 && minimumPassing<=1) || quantum<=0 || wearPerQuantum<=0) return default;
        long captured=available-(long)Math.Floor(available*minimumPassing);
        long units=captured==0 ? 0 : (captured-1)/quantum+1;
        if(units>int.MaxValue/wearPerQuantum) return default;
        return (captured,(int)units*wearPerQuantum);
    }
}
