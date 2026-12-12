using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class NativeDrainFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Native drain: "+why);}
        var key=new CoordinatedKey(1,2,3,4,5);var fence=new NativePathFence(6,5,0,false);
        NativeDrainWindow window=default;
        NativeDrainTicket Input(long input,CoordinatedIntent intent,bool grace,long tick,NativePathFence f)=>
            window.Observe(key,input,intent,f,grace,tick);
        Expect(!Input(1,CoordinatedIntent.Released,true,0,fence).Valid,"no active predecessor");
        Input(2,CoordinatedIntent.Active,false,10,fence);
        var stop=Input(3,CoordinatedIntent.FilteredStop,true,20,fence);
        Expect(stop.Valid&&stop.ActiveInput==2&&stop.StopInput==3,"stop edge");
        Expect(Input(4,CoordinatedIntent.Released,true,100,fence with { Mutation=9 })==stop,"same window not renewed");
        Expect(!stop.Current(key,6,4,19)&&!stop.Current(key,6,4,1521),"clock and expiry");
        Expect(!Input(5,CoordinatedIntent.Released,true,1521,fence).Valid,"expired not renewed");
        Expect(!stop.Current(key with { ControllerEpoch=7 },6,5,100),"controller change");
        Input(6,CoordinatedIntent.Active,false,1600,fence);
        Expect(!Input(7,CoordinatedIntent.Released,true,1601,fence with { Watch=8 }).Valid,"watch changed");
        Input(8,CoordinatedIntent.Active,false,1602,fence);
        Expect(!Input(9,CoordinatedIntent.Released,false,1603,fence).Valid,"no grace");
        Input(10,CoordinatedIntent.Active,false,1604,fence);
        Expect(!Input(11,CoordinatedIntent.Released,true,1605,fence with { Busy=true }).Valid,"writer");
        var walk=new WalkBoundary(Vector3.Zero,Vector3.Zero,0,0,0,0,0,0);
        DrainClientKind Local(WalkBoundary w,int anim=0,WalkBoundaryEvidence e=0)=>
            NativeDrainReference.Client(w,anim,fence,e);
        Expect(Local(walk)==DrainClientKind.QuietLocal,"quiet only");
        Expect(Local(walk with { Count=1 })==DrainClientKind.Pending,"remaining path");
        Expect(Local(walk with { Desired=Vector3.UnitX })==DrainClientKind.Pending,"desired differs");
        Expect(Local(walk,2)==DrainClientKind.Pending,"walking animation");
        Expect(Local(walk with { Driving=1 })==DrainClientKind.Pending,"driving");
        Expect(Local(walk with { Correction=1 })==DrainClientKind.NativeTakeover,"reconciliation");
        Expect(Local(walk with { Server=1 })==DrainClientKind.NativeTakeover,"server");
        Expect(Local(walk,0,WalkBoundaryEvidence.Invalid)==DrainClientKind.Unknown,"invalid sample");
        Expect(NativeDrainReference.Host(1,Vector3.Zero,Vector3.Zero,true).Kind==DrainHostKind.ContinuingReturn,"ongoing without progress");
        var refused=NativeDrainReference.Host(3,Vector3.Zero,Vector3.UnitX,true);
        Expect(refused.Kind==DrainHostKind.NoncontinuingReturn&&refused.RootChanged,"refusal with displacement");
        Expect(NativeDrainReference.Host(2,Vector3.Zero,Vector3.Zero,true).Kind==DrainHostKind.NoncontinuingReturn,"noncontinuing not acknowledgment");
        Expect(NativeDrainReference.Host(3,Vector3.Zero,Vector3.Zero,false).Kind==DrainHostKind.Unknown,"identity change");
        Console.WriteLine($"EFP_NATIVE_DRAIN_REFERENCE_PASS ({n} assertions, no retirement acknowledgment)");
    }
}
