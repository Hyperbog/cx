using System;
using System.Numerics;

namespace CX.Services.Camera;

internal enum GroundProbe { Unknown,Clear,Blocked }
internal enum GroundInputKind { NativeFallback,Requested,Axis,Stopped }
internal readonly record struct GroundInputChoice(float Forward,float Side,GroundInputKind Kind);

// Native input filter only: no render-derived permit, displacement,
// animation write, packet acknowledgement or path lifetime assertion.
internal static class GroundInputPolicy
{
    internal interface IProbe { GroundProbe Probe(float forward,float side); }
    // All three values belong to the INTERNAL client domain. The outer
    // wrapper is resolved separately by the native adapter.
    internal static bool DriveContextMatches(nint callbackInternal,nint capturedInternal,nint currentInternal)
        =>callbackInternal!=0&&callbackInternal==capturedInternal&&callbackInternal==currentInternal;
    internal static GroundProbe Combine(int actual,int desired)
        =>actual is not (0 or 1)||desired is not (0 or 1)?GroundProbe.Unknown:
            actual==1&&desired==1?GroundProbe.Clear:GroundProbe.Blocked;
    internal static bool ValidOrigins(Vector3 a,Vector3 b)
        =>float.IsFinite(a.X)&&float.IsFinite(a.Y)&&float.IsFinite(a.Z)&&
            float.IsFinite(b.X)&&float.IsFinite(b.Y)&&float.IsFinite(b.Z)&&
            Vector3.DistanceSquared(a,b)<=.0004f;
    internal static bool OwnsDrain(bool stopped,long stopAt,long now)
        =>!stopped||(stopAt>=0&&now>=stopAt&&unchecked((ulong)now-(ulong)stopAt)<=1500);
    internal static GroundInputChoice Select<T>(float f,float s,T probe) where T:struct,IProbe
    {
        var fallback=new GroundInputChoice(f,s,GroundInputKind.NativeFallback);
        if(!float.IsFinite(f)||!float.IsFinite(s)||Math.Abs(f)>1||Math.Abs(s)>1||(f==0&&s==0))
            return fallback;
        var full=probe.Probe(f,s);
        if(full==GroundProbe.Unknown)return fallback;
        if(full==GroundProbe.Clear)return new(f,s,GroundInputKind.Requested);
        if(full!=GroundProbe.Blocked)return fallback;
        if(f!=0&&s!=0)
        {
            var forward=probe.Probe(f,0);
            if(forward==GroundProbe.Clear)return new(f,0,GroundInputKind.Axis);
            var side=probe.Probe(0,s);
            if(side==GroundProbe.Clear)return new(0,s,GroundInputKind.Axis);
            if(forward!=GroundProbe.Blocked||side!=GroundProbe.Blocked)return fallback;
        }
        return new(0,0,GroundInputKind.Stopped);
    }
}
