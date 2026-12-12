#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// This is a counterfactual rigid translation of the *final* CPU sample,
// NOT the actual native trajectory or the earlier animated pose.
internal readonly record struct NativeRootChord(Vector3 Start,Vector3 End,bool Valid=true)
{
    internal bool Supported=>Valid&&FiniteWallFace.Finite(Start)&&FiniteWallFace.Finite(End);
}
internal enum ChordPartRole { Body,Graft,Rider }
internal readonly record struct ChordPart(ActorPartEnvelope Sphere,ChordPartRole Role,SampleBodyBox Box=default);
[Flags]
internal enum ChordContact { None=0,BodyInitial=1,BodyImpact=2,GraftInitial=4,GraftImpact=8,
    RiderInitial=16,RiderImpact=32,Unknown=64 }
internal readonly record struct ChordReview(ChordContact Contact,GeometryGap Gaps,double FirstImpact,
    int Work,int Parts,double MaxPartRadius,double CommonRadius,BodyTranslationResult Body=default,BodyBoxResult Precision=default);

internal static class ChordReference
{
    private const GeometryGap Unresolved=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    internal static ChordReview Unknown(GeometryGap gaps,int work=0)
        =>new(ChordContact.Unknown,gaps|Unresolved,double.NaN,work,0,0,0);
    private static bool Translate(NativeRootChord c,ActorPartEnvelope p,out Vector3 start,out double radius)
    {
        start=default;radius=0;
        if(!c.Supported||!CameraRegionalSweep.Bounds(c.Start,c.End,p.Radius,out _,out _)||
            !FiniteWallFace.Finite(p.Center))return false;
        double error=0;
        for(int j=0;j<3;j++)
        {
            // All three stored float values are exact inputs. Round
            // center to float and retain binary64 addition error too.
            double v=(double)p.Center[j]+c.Start[j]-c.End[j];
            start[j]=(float)v;
            double magnitude=Math.Abs((double)p.Center[j])+Math.Abs((double)c.Start[j])+Math.Abs((double)c.End[j]);
            error=Math.BitIncrement(error+Math.BitIncrement(Math.Abs(v-start[j])+magnitude*1e-15));
        }
        radius=Math.BitIncrement(p.Radius+error);
        return CameraRegionalSweep.Bounds(start,p.Center,radius,out _,out _);
    }
    internal static bool Bounds(NativeRootChord c,ReadOnlySpan<ChordPart> parts,out Vector3 lo,out Vector3 hi)
    {
        lo=new(float.MaxValue);hi=new(float.MinValue);
        if(parts.Length==0||parts.Length>ActorClearanceReference.MaxParts)return false;
        foreach(var x in parts)
        {
            if(!Translate(c,x.Sphere,out var a,out double r)||
                !CameraRegionalSweep.Bounds(a,x.Sphere.Center,r,out var l,out var h))return false;
            lo=Vector3.Min(lo,l);hi=Vector3.Max(hi,h);
        }
        return true;
    }
    internal static ChordReview Review(CameraSpatialStore store,GeometryRevision rev,uint actor,NativeRootChord c,
        ReadOnlySpan<ChordPart> parts,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        gaps|=Unresolved;
        if(actor==0||rev==default||rev!=store.Revision||!c.Supported||
            parts.Length==0||parts.Length>ActorClearanceReference.MaxParts||budget<=0||
            (gaps&~Unresolved)!=0)return Unknown(gaps);
        Span<uint> ids=stackalloc uint[512],owners=stackalloc uint[512];ids.Clear();owners.Clear();
        int work=0;
        foreach(var p in parts)
        {
            var s=p.Sphere;
            if(s.Object==0||s.Part==0||(p.Role!=ChordPartRole.Body&&p.Role!=ChordPartRole.Graft&&p.Role!=ChordPartRole.Rider)||
                (p.Role==ChordPartRole.Body)!=(s.Object==actor)||
                (s.Role!=ActorPartRole.Body&&s.Role!=ActorPartRole.Attachment)||
                (s.Role==ActorPartRole.Body)!=(s.Object==actor))return Unknown(gaps,work);
            int seen=ActorIdentityTable.Probe(ids,s.Part,true,ref work,budget);
            if(seen<0||ActorIdentityTable.Probe(owners,s.Object,true,ref work,budget)<0)return Unknown(gaps|GeometryGap.Budget,work);
            if(seen!=0)return Unknown(gaps,work);
        }
        if(ActorIdentityTable.Probe(owners,actor,false,ref work,budget)!=1)return Unknown(gaps,work);
        ChordContact contact=0;double first=double.PositiveInfinity,max=0,common=0;
        BodyTranslationAccumulator body=default;
        bool boxesComplete=true;int boxParts=0,boxInitial=0,boxImpact=0,sphereOnly=0;
        foreach(var p in parts)
        {
            var s=p.Sphere;
            bool box=p.Role==ChordPartRole.Body&&p.Box.Matches(s);
            if(p.Role==ChordPartRole.Body){boxesComplete&=box;if(box)boxParts++;}
            if(!Translate(c,s,out var a,out double r)||!CameraRegionalSweep.Bounds(a,s.Center,r,out var lo,out var hi))
                return Unknown(gaps,work);
            if(work>=budget)return Unknown(gaps|GeometryGap.Budget,work);
            var q=store.Query(rev,lo,hi,scratch,budget-work);work+=q.Work;gaps|=q.Gaps;
            if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Unresolved)!=0)return Unknown(gaps,work);
            max=Math.Max(max,r);
            double d=Math.Abs((double)s.Center.X-c.End.X)+Math.Abs((double)s.Center.Y-c.End.Y)+Math.Abs((double)s.Center.Z-c.End.Z);
            common=Math.Max(common,Math.BitIncrement(Math.BitIncrement(d)+r));
            foreach(ref readonly var t in scratch[..q.Count])
            {
                if(work>=budget)return Unknown(gaps|GeometryGap.Budget,work);
                work++;
                int own=ActorIdentityTable.Probe(owners,t.Object,false,ref work,budget);
                if(own<0)return Unknown(gaps|GeometryGap.Budget,work);
                if(own!=0)return Unknown(gaps,work);
                var hit=CameraSphere.Sweep(a,s.Center,r,t.Triangle,out double at);
                if(hit==EnvelopeContact.Invalid)return Unknown(gaps|GeometryGap.Malformed,work);
                if(p.Role==ChordPartRole.Body)
                    body.Observe(hit,a,s.Center,r,t.Triangle);
                if(box)
                {
                    if(budget-work<BodyBoxSweep.AxisWork)return Unknown(gaps|GeometryGap.Budget,work);
                    work+=BodyBoxSweep.AxisWork;
                    var tighter=BodyBoxSweep.Classify(c,p.Box,t.Triangle);
                    if(tighter==EnvelopeContact.Invalid)boxesComplete=false;
                    else if(tighter==EnvelopeContact.InitialContact)boxInitial++;
                    else if(tighter==EnvelopeContact.Impact)boxImpact++;
                    else if(hit!=EnvelopeContact.Clear)sphereOnly++;
                }
                int shift=p.Role==ChordPartRole.Body?0:p.Role==ChordPartRole.Graft?2:4;
                if(hit==EnvelopeContact.InitialContact)contact|=(ChordContact)(1<<shift);
                if(hit==EnvelopeContact.Impact){contact|=(ChordContact)(2<<shift);first=Math.Min(first,at);}
            }
        }
        var precision=boxesComplete&&boxParts>0?new BodyBoxResult(true,boxParts,boxInitial,boxImpact,sphereOnly):default;
        return new(contact,gaps,first,work,parts.Length,max,common,body.Result,precision);
    }
}
#endif
