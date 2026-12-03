using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class NativeGroundFixture
{
    internal static void Check()
    {
        int count=0;
        void Expect(bool ok,string reason)
        {
            count++;
            if (!ok) throw new InvalidOperationException("Native ground contract: "+reason);
        }
        var a=new NativeGroundObservation(1,2,3,4,Vector3.Zero,Vector3.UnitX,
            true,true,true,false,false,false,false);
        Expect(NativeGroundContract.Screen(a)==NativeGroundBlocker.NativeUnattested,"no permit");
        foreach(var (o,b) in new[]{
            (a with { Session=0UL },NativeGroundBlocker.Identity),
            (a with { Actor=0U },NativeGroundBlocker.Identity),
            (a with { Area=0U },NativeGroundBlocker.Identity),
            (a with { Command=0UL },NativeGroundBlocker.PathUnattested),
            (a with { LocalKeyboard=false },NativeGroundBlocker.NotKeyboard),
            (a with { EmbeddedHost=false },NativeGroundBlocker.Remote),
            (a with { Driving=false },NativeGroundBlocker.NotDriving),
            (a with { ServerPath=true },NativeGroundBlocker.ServerPath),
            (a with { Correction=true },NativeGroundBlocker.Correction),
            (a with { Airborne=true },NativeGroundBlocker.Airborne),
            (a with { Released=true },NativeGroundBlocker.Released),
            (a with { Actual=new(float.NaN,0,0) },NativeGroundBlocker.InvalidPosition),
            (a with { Desired=new(float.PositiveInfinity,0,0) },NativeGroundBlocker.InvalidPosition)})
        {
            Expect(NativeGroundContract.Screen(o)==(b|NativeGroundBlocker.NativeUnattested),"gate "+b);
            var transition=NativeGroundContract.Observe(a,o);
            Expect(transition==NativeGroundTransition.Unknown ||
                transition==NativeGroundTransition.OwnershipChanged,"refuse transition "+b);
        }
        Expect(NativeGroundContract.Observe(a,a with { Desired=Vector3.UnitY })==
            NativeGroundTransition.NoRootProgress,"desired is not actual");
        Expect(NativeGroundContract.Observe(a,a with { Actual=Vector3.UnitX })==
            NativeGroundTransition.RootChanged,"actual changes; route unknown");
        Expect(NativeGroundContract.Observe(a,a with { Command=5 })==
            NativeGroundTransition.OwnershipChanged,"path replacement");
        Expect(NativeGroundContract.Observe(a,a with { Actor=5 })==
            NativeGroundTransition.OwnershipChanged,"actor replacement");
        Expect(NativeGroundContract.Observe(a,a with { Area=5 })==
            NativeGroundTransition.OwnershipChanged,"area replacement");
        Expect(NativeGroundContract.Observe(a,a with { Session=5 })==
            NativeGroundTransition.OwnershipChanged,"session replacement");
        Console.WriteLine($"EFP_NATIVE_GROUND_CONTRACT_SELFCHECK_PASS ({count} assertions)");
    }
}
