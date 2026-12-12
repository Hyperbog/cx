using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class NativeCommandBoundaryFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Native command: "+why);}
        var key=new CoordinatedKey(1,2,3,4,5);
        var walk=new WalkBoundary(Vector3.Zero,Vector3.Zero,0,0,0,0,0,0);
        var a=new NativeCommandStamp(key,10,6,7,CoordinatedIntent.Active,2,new(8,5,0,false),walk);
        NativeCommandBoundary gate=default;
        Expect(gate.Attempt(a)==NativeCommandAttemptKind.Unscoped,"no call");
        Expect(gate.Begin(a,100)==10,"valid call");
        Expect(gate.Attempt(a)==NativeCommandAttemptKind.MatchedActive,"same scope");
        var end=gate.Finish(10,a with { Walk=walk with { Driving=1 } },101);
        Expect(end.Kind==NativeCommandEndKind.SingleMatchedAttempt&&end.Attempts==1&&end.Matched==1&&end.SendStampChanged&&end.PathChanged,"return is descriptive");
        Expect(gate.Attempt(a)==NativeCommandAttemptKind.Unscoped,"consumed");
        gate.Begin(a,100);
        Expect(gate.Finish(10,a,101).Kind==NativeCommandEndKind.NoObservedAttempt,"send stamp not attempt");
        gate.Begin(a,100);
        gate.Attempt(a);gate.Attempt(a);
        Expect(gate.Finish(10,a,100).Kind==NativeCommandEndKind.UnresolvedAttempts,"multiple sends");
        NativeCommandAttemptKind Try(NativeCommandStamp now)
        {gate.Begin(a,100);return gate.Attempt(now);}
        Expect(Try(a with { App=9 })==NativeCommandAttemptKind.ScopeChanged,"internal app change");
        Expect(Try(a with { Thread=9 })==NativeCommandAttemptKind.ScopeChanged,"thread change");
        Expect(Try(a with { Key=key with { ControllerEpoch=6 } })==NativeCommandAttemptKind.ScopeChanged,"controller change");
        Expect(Try(a with { Input=11 })==NativeCommandAttemptKind.ScopeChanged,"input change");
        Expect(Try(a with { Mask=4 })==NativeCommandAttemptKind.InputChanged,"effective keys");
        Expect(Try(a with { Fence=default })==NativeCommandAttemptKind.PathUnknown,"missing watch");
        Expect(Try(a with { Fence=a.Fence with { Busy=true } })==NativeCommandAttemptKind.PathUnknown,"writer in flight");
        Expect(Try(a with { Fence=a.Fence with { Mutation=9 } })==NativeCommandAttemptKind.PathChanged,"same-address path mutation");
        Expect(Try(a with { Walk=walk with { Server=1 } })==NativeCommandAttemptKind.NativeTakeover,"server path");
        Expect(Try(a with { Walk=walk with { Correction=1 } })==NativeCommandAttemptKind.NativeTakeover,"correction");
        var stop=a with { Intent=CoordinatedIntent.FilteredStop,Mask=0 };
        gate.Begin(stop,100);
        Expect(gate.Attempt(stop)==NativeCommandAttemptKind.UnexpectedWhileStopped,"stop still may send");
        gate.Begin(a,100);gate.Begin(a with { Input=11 },100);
        gate.Cancel(10);
        Expect(gate.Token==11&&gate.Finish(10,a,100).Kind==NativeCommandEndKind.Unknown,"nested old token");
        gate.Cancel(11);
        Expect(gate.Token==0,"cancel");
        Expect(gate.Begin(a with { Mask=0 },100)==0,"inconsistent input");
        Console.WriteLine($"EFP_NATIVE_COMMAND_BOUNDARY_PASS ({n} assertions, pre-transmission observation only)");
    }
}
