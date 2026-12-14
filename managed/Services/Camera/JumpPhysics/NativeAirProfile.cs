using System;
using System.Numerics;

namespace CX.Services.Camera;

// Existing engine rates, not a D&D ability-score calculation. Preserve
// native walk/run selection; retain the previous airborne speed ceiling.
internal readonly record struct NativeAirProfile(float Walk,float Run)
{
    internal static NativeAirProfile Read(float walkMm,float runMm)
        => new(Valid(walkMm)?MathF.Min(walkMm*.001f,AirMomentumMotor.MaxSpeed):2.6f,
               Valid(runMm)?MathF.Min(runMm*.001f,AirMomentumMotor.MaxSpeed):AirMomentumMotor.MaxSpeed);
    private static bool Valid(float rate)=>float.IsFinite(rate)&&rate>=100f&&rate<=12000f;
    internal float Ceiling=>MathF.Max(Walk,Run);
    internal float Select(bool run,bool walk,bool back,bool side)
        =>run?Run:walk||back?Walk:side?MathF.Min(1.6000001f,Ceiling):0f;
}
internal readonly record struct AirMovementIdentity(nint Module,nint Player,nint Area,uint ActorId,uint AreaId)
{
    internal bool Valid=>Module!=0&&Player!=0&&Area!=0&&ActorId!=0&&AreaId!=0;
}
internal readonly record struct AirDriveIntent(AirMovementIdentity Owner,long Tick,Vector2 Wish,float Speed)
{
    internal bool Current(AirMovementIdentity owner,long now)=>Owner.Valid&&Owner==owner&&now>=Tick&&
        unchecked((ulong)now-(ulong)Tick)<250&&float.IsFinite(Wish.X)&&float.IsFinite(Wish.Y)&&
        float.IsFinite(Speed)&&Speed>0f&&Speed<=AirMomentumMotor.MaxSpeed;
}
