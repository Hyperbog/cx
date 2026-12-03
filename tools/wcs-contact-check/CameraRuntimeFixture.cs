using System;
using CX.Services.WorldCollision;

internal static class CameraRuntimeFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Runtime eligibility: "+label);
        }
        CameraRuntimeBlocker Run(CameraReferenceKind kind=CameraReferenceKind.ClearReference,
            GeometryGap gaps=0,bool same=true,double ms=.5,long bytes=100,
            double limit=1,long byteLimit=65536)
            => CameraRuntimeEligibility.Assess(kind,gaps,same,ms,bytes,limit,byteLimit);
        Expect(Run()==CameraRuntimeBlocker.NativeUnattested,"no native permit even on hypothetical clear");
        Expect(Run(ms:1,bytes:65536)==CameraRuntimeBlocker.NativeUnattested,"inclusive budgets");
        Expect(Run(ms:1.01).HasFlag(CameraRuntimeBlocker.TimeBudget),"time exceeded");
        Expect(Run(bytes:65537).HasFlag(CameraRuntimeBlocker.AllocationBudget),"allocation exceeded");
        Expect(Run(same:false).HasFlag(CameraRuntimeBlocker.Expired),"expired");
        Expect(Run(gaps:GeometryGap.Budget).HasFlag(CameraRuntimeBlocker.WorkBudget),"work exhausted");
        Expect(Run(gaps:(GeometryGap)128).HasFlag(CameraRuntimeBlocker.Incomplete),"unknown gap");
        foreach(var kind in Enum.GetValues<CameraReferenceKind>())
            Expect(Run(kind).HasFlag(CameraRuntimeBlocker.NotClear)==
                (kind!=CameraReferenceKind.ClearReference),"kind "+kind);
        foreach(double x in new[]{double.NaN,double.PositiveInfinity,-1})
            Expect(Run(ms:x).HasFlag(CameraRuntimeBlocker.InvalidMeasurement),"invalid time");
        Expect(Run(bytes:-1).HasFlag(CameraRuntimeBlocker.InvalidMeasurement),"invalid bytes");
        Expect(Run(limit:0).HasFlag(CameraRuntimeBlocker.InvalidMeasurement),"invalid deadline");
        Expect(Run(byteLimit:-1).HasFlag(CameraRuntimeBlocker.InvalidMeasurement),"invalid allocation budget");
        var all=Run(CameraReferenceKind.Refused,GeometryGap.Budget,false,2,70000);
        Expect((all&(CameraRuntimeBlocker.NativeUnattested|CameraRuntimeBlocker.Incomplete|
            CameraRuntimeBlocker.Refused|CameraRuntimeBlocker.NotClear|CameraRuntimeBlocker.Expired|
            CameraRuntimeBlocker.TimeBudget|CameraRuntimeBlocker.AllocationBudget|
            CameraRuntimeBlocker.WorkBudget))== (CameraRuntimeBlocker)383,"combined blockers");
        Console.WriteLine($"EFP_RUNTIME_ELIGIBILITY_SELFCHECK_PASS ({checks} assertions)");
    }
}
