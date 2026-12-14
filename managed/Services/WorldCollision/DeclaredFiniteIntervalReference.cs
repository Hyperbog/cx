#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct DeclaredFiniteScope(GeometryRevision World,uint Actor,long From,long To)
{
    internal bool Valid=>World.Session!=0&&World.Scene!=0&&World.Revision!=0&&Actor!=0&&From>=0&&To>From;
}
internal enum FinitePartRole { Unknown,Body,Equipment,View }
internal enum FiniteFaceRole { Unknown,BarrierCandidate,SupportCandidate }
internal readonly record struct DeclaredFinitePart(DeclaredFiniteScope Scope,uint Id,uint Owner,
    FinitePartRole Role,SampleBodyBox Start,SampleBodyBox End,double? VertexReserve);
internal readonly record struct DeclaredFiniteFace(DeclaredFiniteScope Scope,uint Id,uint Owner,
    FiniteFaceRole Role,MotionTriangle Start,MotionTriangle End,double? VertexReserve);
[Flags]
internal enum FiniteContactRole { None=0,BodyBarrier=1,EquipmentBarrier=2,ViewBarrier=4,
    BodySupport=8,EquipmentSupport=16,ViewSupport=32 }
internal enum FiniteIntervalKind { Unknown,NoCandidateContact,PotentialContact }
internal readonly record struct FiniteIntervalResult(FiniteIntervalKind Kind,FiniteContactRole Start,
    FiniteContactRole End,FiniteContactRole Swept,GeometryGap Gaps,int Pairs,int Work);

// One common declared time interval. Every vertex must lie within the
// supplied reserve of its corresponding endpoint chord, including endpoint
// numeric uncertainty. Endpoint boxes must enclose all relevant vertices.
// This is a finite reference query, not a native or physical-state permit.
internal static class DeclaredFiniteIntervalReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private const int PairWork=64; // abstract work units, not a latency claim
    private static double Up(double x)=>Math.BitIncrement(x);
    private static bool Reserve(double? x)=>x is double r&&double.IsFinite(r)&&r>=0&&
        r<=CameraRegionalSweep.CoordinateLimit;
    private static float Lower(double x)
    {float f=(float)x;return f>x?MathF.BitDecrement(f):f;}
    private static float Upper(double x)
    {float f=(float)x;return f<x?MathF.BitIncrement(f):f;}

    // Convex interpolation of endpoint boxes plus an axis-wise curvature
    // reserve, conservatively enlarged to constant half extents. The
    // translated end box then uses the existing common-time SAT sweep.
    private static bool Prepare(DeclaredFinitePart p,out NativeRootChord chord,
        out SampleBodyBox expanded,out double radius)
    {
        chord=default;expanded=default;radius=0;
        if(!p.Start.Supported||!p.End.Supported||!Reserve(p.VertexReserve)||
            !ActorClearanceReference.Envelope(p.Owner,p.Id,ActorPartRole.Body,p.Start.Lo,p.Start.Hi,out var a)||
            !ActorClearanceReference.Envelope(p.Owner,p.Id,ActorPartRole.Body,p.End.Lo,p.End.Hi,out var b))return false;
        Vector3 lo=default,hi=default;
        for(int j=0;j<3;j++)
        {
            double h=Up(Math.Max(Math.Max((double)a.Center[j]-p.Start.Lo[j],(double)p.Start.Hi[j]-a.Center[j]),
                Math.Max((double)b.Center[j]-p.End.Lo[j],(double)p.End.Hi[j]-b.Center[j])));
            h=Up(h+p.VertexReserve!.Value);
            lo[j]=Lower(Math.BitDecrement((double)b.Center[j]-h));
            hi[j]=Upper(Up((double)b.Center[j]+h));
        }
        expanded=new(lo,hi,true);chord=new(a.Center,b.Center);
        radius=Math.Max(a.Radius,b.Radius);
        return expanded.Supported&&chord.Supported&&CameraRegionalSweep.Bounds(a.Center,b.Center,radius,out _,out _);
    }

    private static FiniteContactRole Role(FinitePartRole part,FiniteFaceRole face)=>
        (FiniteContactRole)(1<<((int)part-1+(face==FiniteFaceRole.SupportCandidate?3:0)));

    // Optional caller-owned scratch, indexed by supplied face order. Read
    // ONLY after a non-Unknown result. OR across all body/barrier pairs;
    // never interpret equipment or support contact as a body veto.
    internal static FiniteIntervalResult Review(DeclaredFiniteScope scope,
        ReadOnlySpan<DeclaredFinitePart> parts,ReadOnlySpan<DeclaredFiniteFace> faces,
        GeometryGap gaps,int budget,Span<byte> bodyBarrierFaces=default)
    {
        gaps|=Permanent;int work=0,pairs=0;
        FiniteIntervalResult Unknown(GeometryGap why)=>new(FiniteIntervalKind.Unknown,0,0,0,gaps|why,0,work);
        if(!scope.Valid||parts.Length==0||faces.Length==0||
            parts.Length>ActorClearanceReference.MaxParts||faces.Length>CameraGeometrySnapshot.MaxTriangles||
            (gaps&~Permanent)!=0||(!bodyBarrierFaces.IsEmpty&&bodyBarrierFaces.Length!=faces.Length))return Unknown(0);
        if((long)parts.Length+faces.Length+(long)parts.Length*faces.Length*PairWork>budget)
            return Unknown(GeometryGap.Budget);
        bodyBarrierFaces.Clear();
        uint last=0;
        foreach(ref readonly var f in faces)
        {
            work++;
            if(f.Scope!=scope||f.Id<=last||f.Owner==0||f.Owner==scope.Actor||
                f.Role is not (FiniteFaceRole.BarrierCandidate or FiniteFaceRole.SupportCandidate)||
                !Reserve(f.VertexReserve)||!CameraRegionalSweep.Supported(f.Start)||
                !CameraRegionalSweep.Supported(f.End))return Unknown(GeometryGap.Malformed);
            last=f.Id;
        }
        FiniteContactRole start=0,end=0,swept=0;last=0;
        foreach(ref readonly var p in parts)
        {
            work++;
            if(p.Scope!=scope||p.Id<=last||p.Owner==0||
                p.Role is not (FinitePartRole.Body or FinitePartRole.Equipment or FinitePartRole.View)||
                !Prepare(p,out var chord,out var expanded,out double radius))return Unknown(GeometryGap.Malformed);
            last=p.Id;
            for(int i=0;i<faces.Length;i++)
            {
                ref readonly var f=ref faces[i];
                work+=PairWork;pairs++;
                if(f.Owner==p.Owner)return Unknown(GeometryGap.SceneInventory);
                var a=BodyBoxSweep.Classify(new(chord.Start,chord.Start),p.Start,f.Start);
                var b=BodyBoxSweep.Classify(new(chord.End,chord.End),p.End,f.End);
                if(a==EnvelopeContact.Invalid||b==EnvelopeContact.Invalid)return Unknown(GeometryGap.Malformed);
                bool hit;
                if(f.VertexReserve==0&&f.Start.A==f.End.A&&f.Start.B==f.End.B&&f.Start.C==f.End.C)
                {
                    var c=BodyBoxSweep.Classify(chord,expanded,f.Start);
                    if(c==EnvelopeContact.Invalid)return Unknown(GeometryGap.Malformed);
                    hit=c!=EnvelopeContact.Clear;
                }
                else
                {
                    var c=DeclaredObstacleChordReference.Review(chord.Start,chord.End,radius,
                        f.Start,f.End,p.VertexReserve,f.VertexReserve);
                    if(c==DynamicReserveKind.Unknown)return Unknown(GeometryGap.Transform);
                    hit=c==DynamicReserveKind.PotentialContact;
                }
                var role=Role(p.Role,f.Role);
                if(a!=EnvelopeContact.Clear)start|=role;
                if(b!=EnvelopeContact.Clear)end|=role;
                if(hit||a!=EnvelopeContact.Clear||b!=EnvelopeContact.Clear)
                {
                    swept|=role;
                    if(role==FiniteContactRole.BodyBarrier&&!bodyBarrierFaces.IsEmpty)bodyBarrierFaces[i]=1;
                }
            }
        }
        return new(swept!=0?FiniteIntervalKind.PotentialContact:FiniteIntervalKind.NoCandidateContact,
            start,end,swept,gaps,pairs,work);
    }
}
#endif
