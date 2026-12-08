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
