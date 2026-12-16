using System;
using System.Numerics;

namespace CX.Services.Camera;

internal enum GroundProbe { Unknown,Clear,Blocked }
internal enum GroundInputKind { NativeFallback,Requested,Axis,Stopped,ContactTangent }
internal readonly record struct GroundInputChoice(float Forward,float Side,GroundInputKind Kind);

// Stack-local identity shared by the probes for one input decision only.
internal readonly record struct GroundProbeScope(nint Module,nint Area,uint AreaId,uint ActorId,
    nint Path,Vector3 Actual,Vector3 Desired,float Radius,float Height)
{
    internal bool Bind(ref GroundProbeScope? first)
    {
        first??=this;
        return first.Value==this;
    }
}

// Continuity never caches a clearance verdict. A retained axis must pass
// a fresh probe before use. Confirm resumption of a held blocked direction.
internal struct GroundInputContinuity
{
    private float _f,_s;
    private Vector2 _heading;
    private GroundInputChoice _last;
    private long _until,_tick;
    private bool _valid,_clearOnce;
    internal void Reset()=>this=default;
    internal GroundInputChoice Select<T>(float f,float s,Vector2 heading,long now,T probe)
        where T:struct,GroundInputPolicy.IProbe
    {
        bool same=_valid&&f==_f&&s==_s&&now>=_tick&&now-_tick<=150&&
            Vector2.DistanceSquared(heading,_heading)<=.0001f;
        if(!same)Reset();
        // Recover the pre-ARCH4 hold. Keep the original decision scope
        // across the fresh axis check and any subsequent fallback probes.
        GroundInputChoice next;
        if(same&&_last.Kind==GroundInputKind.Axis&&now<_until)
        {
            var retained=probe.Probe(_last.Forward,_last.Side);
            next=retained switch
            {
                GroundProbe.Clear=>_last,
                GroundProbe.Blocked=>GroundInputPolicy.Select(f,s,probe,knownBlocked:_last),
                _=>new(f,s,GroundInputKind.NativeFallback)
            };
        }
        else next=GroundInputPolicy.Select(f,s,probe);
        if(same&&_last.Kind==GroundInputKind.Stopped&&next.Kind==GroundInputKind.Requested)
        {
            if(!_clearOnce){_clearOnce=true;next=_last;}
            else _clearOnce=false;
        }
        else _clearOnce=false;
        if(next.Kind==GroundInputKind.Axis&&(!same||next!=_last||now>=_until))
            _until=now+80;
        _valid=next.Kind!=GroundInputKind.NativeFallback&&float.IsFinite(heading.X)&&float.IsFinite(heading.Y);
        _f=f;_s=s;_heading=heading;_last=next;_tick=now;
        return next;
    }
}

// Native input filter only: no render-derived permit, displacement,
// animation write, packet acknowledgement or path lifetime assertion.
internal static class GroundInputPolicy
{
    internal interface IProbe
    {
        GroundProbe Probe(float forward,float side);
        bool TryContactSlide(float forward,float side,out GroundInputChoice choice)
        {choice=default;return false;}
    }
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
    internal static GroundInputChoice Select<T>(float f,float s,T probe,GroundInputChoice? knownBlocked=null) where T:struct,IProbe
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
            // Only an already requested component can be emitted by the
            // existing digital first-person drive transport.
            if(!knownBlocked.HasValue&&probe.TryContactSlide(f,s,out var tangent)&&tangent.Kind==GroundInputKind.ContactTangent&&
                ((tangent.Forward==f&&tangent.Side==0)||(tangent.Forward==0&&tangent.Side==s)))return tangent;
            for(int i=0;i<2;i++)
            {
                bool side=i==1;
                float cf=side?0:f,cs=side?s:0;
                if(knownBlocked is { } prior&&prior.Forward==cf&&prior.Side==cs)continue;
                var component=probe.Probe(cf,cs);
                if(component==GroundProbe.Clear)return new(cf,cs,GroundInputKind.Axis);
                if(component!=GroundProbe.Blocked)return fallback;
            }
        }
        return new(0,0,GroundInputKind.Stopped);
    }
}
