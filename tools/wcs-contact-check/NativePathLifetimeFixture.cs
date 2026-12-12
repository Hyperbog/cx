using System;
using CX.Services.WorldCollision;

internal static class NativePathLifetimeFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Native lifetime: "+why);}
        NativePathLifetime path=default;
        Expect(path.Generation==0,"unobserved");
        path.Begin(1);Expect(path.Generation==0,"in flight");
        Expect(path.Complete(1,true)&&path.Generation==1,"first install");
        path.Begin(2);Expect(path.Generation==0,"same-buffer overwrite invalidates");
        Expect(path.Complete(2,true)&&path.Generation==2,"new generation");
        path.Begin(3);path.Begin(4);
        Expect(!path.Complete(3,true)&&path.Generation==0,"nested stale completion");
        Expect(path.Complete(4,true)&&path.Generation==4,"nested current");
        path.Begin(5);Expect(!path.Complete(5,false)&&path.Generation==0,"clear or failed readback");
        path.Begin(6);path.Retire();Expect(!path.Complete(6,true),"revoked");
        path.Begin(0);Expect(!path.Complete(0,true),"invalid serial");
        // A release can observe the existing path but cannot establish a
        // new path watch. Negative fence evidence cannot authorize motion.
        int fenceStart=n;
        Expect(NativePathFence.KeepWatch(true,false,false),"new active watch");
        Expect(NativePathFence.KeepWatch(false,true,true),"same scope residual watch");
        Expect(!NativePathFence.KeepWatch(false,true,false),"no fresh release watch");
        Expect(!NativePathFence.KeepWatch(false,false,true),"grace ended");
        path.Retire();
        NativePathFence F()=>new(10,11,path.Mutation,false);
        var prior=F();
        Expect(NativePathFence.AllowsLegacyWrite(prior,F()),"unchanged observed scope");
        Expect(NativePathFence.AllowsLegacyWrite(default,default),"unavailable observer historical fallback");
        Expect(!NativePathFence.AllowsLegacyWrite(prior,default),"lost watch");
        Expect(!NativePathFence.AllowsLegacyWrite(default,prior),"new scope during native call");
        Expect(!NativePathFence.AllowsLegacyWrite(prior,prior with { Epoch=12 }),"controller replaced");
        Expect(!NativePathFence.AllowsLegacyWrite(prior,prior with { Watch=12 }),"watch replaced");
        var busy=prior with { Busy=true };
        Expect(!NativePathFence.AllowsLegacyWrite(prior,busy)&&
            !NativePathFence.AllowsLegacyWrite(busy,busy),"in-flight writer");
        path.Begin(20);Expect(!NativePathFence.AllowsLegacyWrite(prior,F()),"same buffer installer entry veto");
        var installed=F();
        Expect(path.Complete(20,true)&&F()==installed,"completion retains mutation");
        path.Advanced(21);Expect(path.Generation==20&&!NativePathFence.AllowsLegacyWrite(installed,F()),"cursor advance veto");
        var advanced=F();
        path.Begin(22);Expect(!path.Complete(22,false)&&path.Generation==0&&
            !NativePathFence.AllowsLegacyWrite(advanced,F()),"clear/failed readback veto");
        var failed=F();
        path.InvalidateObservation();Expect(F()==failed,"failed observation retains mutation evidence");
        path.Begin(23);path.Begin(24);
        Expect(!path.Complete(23,true)&&path.Mutation==24&&path.Complete(24,true),"nested writer preserves latest mutation");
        Console.WriteLine($"EFP_NATIVE_PATH_FENCE_SELFCHECK_PASS ({n-fenceStart} assertions, stale legacy edit veto, residual watch, no movement authorization)");
        var a=new NativeWireAttempt(7,8,9,10,255,1,1000);
        Expect(a.Candidate(9,10,255,1000,250),"same byte");
        Expect(!a.Candidate(9,10,0,1001,250),"no modulo inference");
        Expect(!a.Candidate(9,10,511,1001,250),"invalid host byte");
        Expect(!a.Candidate(9,10,255,999,250),"future");
        Expect(!a.Candidate(9,10,255,1250,250),"expired");
        Expect(!a.Candidate(8,10,255,1001,250),"actor changed");
        Expect(!a.Candidate(9,11,255,1001,250),"area changed");
        var b=a with { Serial=9,Input=10,Sequence=0,Tick=1010 };
        Expect(b.Candidate(9,10,0,1011,250),"zero valid after wrap");
        Expect(!b.Candidate(9,10,255,1011,250),"previous byte not paired");
        Expect(!(b with { Input=0 }).Candidate(9,10,0,1011,250),"no input");
        Expect(!b.Candidate(9,10,0,1011,0),"invalid lease");
        Console.WriteLine($"EFP_NATIVE_PATH_LIFETIME_SELFCHECK_PASS ({n} assertions, observed generations, byte association only)");
    }
}
