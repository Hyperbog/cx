#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct DeclaredClearWitness(DeclaredFiniteScope Scope,Vector3 Root);
internal enum DeclaredRecoveryKind { Unknown,NoInitialContact,NewContact,Inward,Tangent,PlaneRelief,FiniteRelief }
internal readonly record struct DeclaredRecoveryResult(DeclaredRecoveryKind Kind,Vector3 End,
    int Initial,int Remaining,int Improving,int Tangent,int Inward,int NewPairs,
    FiniteContactRole OtherContacts,GeometryGap Gaps,int Work);

// Fixed declared boxes and static triangles only. Witness is a hypothetical
// clear placement of these SAME boxes, not observed history or a reachable
// native route. No inferred side from winding, actor root or nearest exit.
internal static class DeclaredOverlapRecoveryReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private const double WitnessMargin=.00001;
    private const int PairWork=64;

    private static int Axis(in MotionTriangle f)
    {
        for(int j=0;j<2;j++)if(f.A[j]==f.B[j]&&f.A[j]==f.C[j])return j;
        return -1;
    }

    // Exact geometric set inclusion for translated *boxes*. For each
    // point of an existing finite triangle, coordinate membership is an
    // interval in time. If no moving coordinate can admit a new point,
    // intersection with that triangle can only shrink. SAT slack is not
    // proof that the initial box actually spans the normal coordinate.
    private static bool Shrinking(SampleBodyBox b,in MotionTriangle f,int axis,int side,
        Vector3 root,Vector3 target)
    {
        for(int j=0;j<3;j++)
        {
            double d=(double)target[j]-root[j];
            if(d==0)continue;
            if(j==axis)
            {
                if((side>0&&b.Hi[j]<f.A[j])||(side<0&&b.Lo[j]>f.A[j]))return false;
            }
            else if(d>0?Math.Max(f.A[j],Math.Max(f.B[j],f.C[j]))>b.Hi[j]:
                Math.Min(f.A[j],Math.Min(f.B[j],f.C[j]))<b.Lo[j])return false;
        }
        return true;
    }

    internal static DeclaredRecoveryResult Review(DeclaredFiniteScope scope,Vector3 root,Vector3 target,
        DeclaredClearWitness? witness,ReadOnlySpan<DeclaredFinitePart> parts,
        ReadOnlySpan<DeclaredFiniteFace> faces,GeometryGap gaps,int budget)
    {
        gaps|=Permanent;int work=0,initial=0,remaining=0,improving=0,tangent=0,inward=0,newPairs=0;
        bool shrinking=true,body=false;FiniteContactRole other=0;
        DeclaredRecoveryResult Unknown(GeometryGap why)=>new(DeclaredRecoveryKind.Unknown,root,0,0,0,0,0,0,0,gaps|why,work);
        DeclaredRecoveryResult Result(DeclaredRecoveryKind k)=>new(k,k==DeclaredRecoveryKind.FiniteRelief?target:root,
            initial,remaining,improving,tangent,inward,newPairs,other,gaps,work);
        if(!scope.Valid||witness is not DeclaredClearWitness w||w.Scope!=scope||
            w.Root.Z!=root.Z||root.Z!=target.Z||
            !CameraRegionalSweep.Bounds(root,target,1,out _,out _)||
            !CameraRegionalSweep.Bounds(root,w.Root,1,out _,out _)||
            parts.Length==0||parts.Length>ActorClearanceReference.MaxParts||
            faces.Length==0||faces.Length>CameraGeometrySnapshot.MaxTriangles||(gaps&~Permanent)!=0)
            return Unknown(GeometryGap.Transform);
        if((long)parts.Length+faces.Length+(long)parts.Length*faces.Length*PairWork>budget)
            return Unknown(GeometryGap.Budget);
        uint last=0;
        foreach(ref readonly var f in faces)
        {
            work++;
            if(f.Scope!=scope||f.Id<=last||f.Owner==0||f.Owner==scope.Actor||
                f.Start!=f.End||f.VertexReserve!=0||!CameraRegionalSweep.Supported(f.Start)||
                f.Role is not (FiniteFaceRole.BarrierCandidate or FiniteFaceRole.SupportCandidate)||
                (f.Role==FiniteFaceRole.SupportCandidate&&(f.Start.A.Z!=f.Start.B.Z||f.Start.A.Z!=f.Start.C.Z)))
                return Unknown(GeometryGap.Malformed);
            last=f.Id;
        }
        last=0;
        foreach(ref readonly var p in parts)
        {
            work++;
            if(p.Scope!=scope||p.Id<=last||p.Owner==0||p.Start!=p.End||p.VertexReserve!=0||!p.Start.Supported||
                p.Role is not (FinitePartRole.Body or FinitePartRole.Equipment or FinitePartRole.View)||
                (p.Role==FinitePartRole.Body&&p.Owner!=scope.Actor))return Unknown(GeometryGap.Malformed);
            last=p.Id;body|=p.Role==FinitePartRole.Body;
            var end=DeclaredDirectionalSlideReference.Shift(p.Start,root,target);
            var clear=DeclaredDirectionalSlideReference.Shift(p.Start,root,w.Root);
            if(!end.Supported||!clear.Supported)return Unknown(GeometryGap.Transform);
            foreach(ref readonly var f in faces)
            {
                work+=PairWork;
                if(f.Owner==p.Owner)return Unknown(GeometryGap.SceneInventory);
                var t=f.Start;
                var at=BodyBoxSweep.Classify(new(root,root),p.Start,t);
                // Reverse the exact fixed-box chord; same occupied set.
                var sweep=BodyBoxSweep.Classify(new(target,root),p.Start,t);
                var finish=BodyBoxSweep.Classify(new(target,target),end,t);
                if(at==EnvelopeContact.Invalid||sweep==EnvelopeContact.Invalid||finish==EnvelopeContact.Invalid)
                    return Unknown(GeometryGap.Malformed);
                bool hit=at!=EnvelopeContact.Clear||sweep!=EnvelopeContact.Clear||finish!=EnvelopeContact.Clear;
                if(p.Role!=FinitePartRole.Body||f.Role!=FiniteFaceRole.BarrierCandidate)
                {
                    if(hit)other|=(FiniteContactRole)(1<<((int)p.Role-1+(f.Role==FiniteFaceRole.SupportCandidate?3:0)));
                    continue;
                }
                // Clear-side witness must be clear of ALL supplied body
                // barrier pairs, not just the currently contacting ones.
                if(BodyBoxSweep.Classify(new(w.Root,w.Root),clear,t)!=EnvelopeContact.Clear)
                    return Unknown(GeometryGap.Transform);
                if(at==EnvelopeContact.Clear)
                {if(hit)newPairs++;continue;}
                initial++;if(finish!=EnvelopeContact.Clear)remaining++;
                int axis=Axis(t);
                if(axis<0)return Unknown(GeometryGap.Transform);
                double plane=t.A[axis];
                int side=(double)clear.Lo[axis]-plane>WitnessMargin?1:
                    (double)clear.Hi[axis]-plane< -WitnessMargin?-1:0;
                if(side==0)return Unknown(GeometryGap.Transform);
                double change=side*((double)target[axis]-root[axis]);
                if(change<0)inward++;
                else if(change>0)improving++;
                else tangent++;
                shrinking&=Shrinking(p.Start,t,axis,side,root,target);
            }
        }
        if(!body)return Unknown(GeometryGap.SceneInventory);
        return Result(newPairs>0?DeclaredRecoveryKind.NewContact:initial==0?DeclaredRecoveryKind.NoInitialContact:
            inward>0?DeclaredRecoveryKind.Inward:improving==0?DeclaredRecoveryKind.Tangent:
            shrinking?DeclaredRecoveryKind.FiniteRelief:DeclaredRecoveryKind.PlaneRelief);
    }
}
#endif
