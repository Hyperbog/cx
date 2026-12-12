#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum ContactReliefKind { Unknown,NoInitialContact,NewImpact,Inward,PlaneTangent,Improving }
internal readonly record struct ContactReliefResult(ContactReliefKind Kind,Vector3 End,
    int Initial,int Improving,int Tangent,int Inward,int Unresolved,int NewContacts,int Work,GeometryGap Gaps)
{
    internal ActorRuntimeBlocker Blockers=>ActorRuntimeEligibility.HardBlockers;
}

// Declared fixed-pose clear-side placement, NOT a previously observed
// animation frame or native history. For each initially contacting pair,
// the whole translated shape must lie strictly on one side of its plane
// at the witness. Do not infer side from current root, winding or nearest
// exit. Limit this reference to coordinate-aligned vertical faces.
internal static class ContactReliefReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const double WitnessMargin=.00001;
    private static int Axis(in MotionTriangle t)
    {
        for(int i=0;i<2;i++)if(t.A[i]==t.B[i]&&t.A[i]==t.C[i])return i;
        return -1;
    }

    internal static ContactReliefResult Review(CameraSpatialStore store,GeometryRevision revision,
        uint actor,ActorCompoundSample sample,CameraEnvelope camera,Vector3? declaredClearRoot,
        Vector3 target,Span<SpatialTriangle> scratch,int budget)
    {
        var root=sample.Root;var gaps=sample.Gaps|Permanent;
        int work=0,initial=0,improving=0,tangent=0,inward=0,unresolved=0,newContacts=0;
        ContactReliefResult Result(ContactReliefKind kind)=>new(kind,
            kind==ContactReliefKind.Improving?target:root,initial,improving,tangent,inward,unresolved,newContacts,work,gaps);
        ContactReliefResult Budget(){gaps|=GeometryGap.Budget;return Result(ContactReliefKind.Unknown);}
        bool Charge(int cost){if(budget-work<cost)return false;work+=cost;return true;}
        if(revision==default||revision!=store.Revision||actor!=sample.Actor||budget<=0||
            target==root||target.Z!=root.Z||sample.Numeric!=sample.Parts.Length||sample.Unclassified!=0||
            (gaps&~Permanent)!=0||!CompoundSweepReference.Bounds(actor,sample,camera,new(target,root),out var lo,out var hi))
            return Result(ContactReliefKind.Unknown);
        Vector3 delta=target-root;
        // Camera uses a float delta; require that it represents exactly the
        // same stored-root displacement as the double box sweep.
        for(int j=0;j<3;j++)if((double)target[j]-root[j]!=(double)delta[j])
            return Result(ContactReliefKind.Unknown);
        bool witness=declaredClearRoot is Vector3 w&&w.Z==root.Z&&
            CompoundSweepReference.Bounds(actor,sample,camera,new(w,root),out _,out _);

        var q=store.Query(revision,lo,hi,scratch,budget);
        work=q.Work;gaps|=q.Gaps;
        if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0)return Result(ContactReliefKind.Unknown);
        var owners=new HashSet<uint>{actor};
        foreach(var p in sample.Parts){if(!Charge(1))return Budget();owners.Add(p.Owner);}
        // Compare initial and continuous pair tests. A formerly clear pair
        // cannot be excused by relief of another pair, even on the same wall.
        void Pair(EnvelopeContact at,EnvelopeContact sweep,int axis,double low,double high,double plane)
        {
            if(at==EnvelopeContact.Invalid||sweep==EnvelopeContact.Invalid){unresolved++;return;}
            if(at==EnvelopeContact.Clear)
            {if(sweep!=EnvelopeContact.Clear)newContacts++;return;}
            initial++;
            if(!witness||axis<0||sweep==EnvelopeContact.Clear){unresolved++;return;}
            double shift=(double)declaredClearRoot!.Value[axis]-root[axis];
            int side=low+shift-plane>WitnessMargin?1:
                high+shift-plane< -WitnessMargin?-1:0;
            if(side==0){unresolved++;return;}
            // For the fixed support interval g(t)=g(0)+side*d*t.
            // This is signed plane clearance, not finite-triangle overlap
            // volume, actual mesh penetration depth or a native escape proof.
            double change=side*((double)target[axis]-root[axis]);
            if(change>0)improving++;
            else if(change<0)inward++;
            else tangent++;
        }
        foreach(ref readonly var item in scratch[..q.Count])
        {
            if(!Charge(64))return Budget();
            var t=item.Triangle;
            if(owners.Contains(item.Object)||!CameraRegionalSweep.Supported(t))return Result(ContactReliefKind.Unknown);
            int axis=Axis(t);double low=0,high=0,plane=axis<0?0:t.A[axis];
            if(axis>=0&&!camera.TryAxisSupport(axis,out low,out high))return Result(ContactReliefKind.Unknown);
            var at=camera.SweepTriangle(t.A,t.B,t.C,Vector3.Zero,out _);
            var sweep=camera.SweepTriangle(t.A,t.B,t.C,delta,out _);
            Pair(at,sweep,axis,low,high,plane);
            foreach(var p in sample.Parts)
            {
                if(!Charge(2*BodyBoxSweep.AxisWork+1))return Budget();
                var b=p.Bounds;
                Pair(BodyBoxSweep.Classify(new(root,root),b,t),
                    BodyBoxSweep.Classify(new(target,root),b,t),axis,
                    axis<0?0:b.Lo[axis],axis<0?0:b.Hi[axis],plane);
            }
        }
        return Result(unresolved>0?ContactReliefKind.Unknown:
            newContacts>0?ContactReliefKind.NewImpact:inward>0?ContactReliefKind.Inward:
            improving>0?ContactReliefKind.Improving:initial>0?ContactReliefKind.PlaneTangent:
            ContactReliefKind.NoInitialContact);
    }
}
#endif
