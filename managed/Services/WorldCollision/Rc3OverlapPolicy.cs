#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Restricted existing-overlap prevention. The outward point is a
// counterfactual fixed-box witness, not an observed past pose or a move.
// The caller MUST corroborate the near/far and outward root chords natively.
// Only reject inward motion; never supply new movement permission.
internal static class Rc3OverlapPolicy
{
    private const double Margin=.005;
    private const double MaxWitness=.75;
    // Native input must already be clear. Corroborate the finite wall
    // using zero-radius brackets, then require an ordinary creature-aware
    // outward query and repeat the clear bracket. Never promote a refusal.
    internal static bool ClientVeto(int actual,int desired,int near,int far,int outward,int repeat,bool current)
        =>current&&actual==1&&desired==1&&near==1&&far==0&&outward==1&&repeat==1;
    internal static bool TryFind(ReadOnlySpan<SampleBodyBox> boxes,ReadOnlySpan<MotionTriangle> faces,
        Vector3 root,Vector2 delta,float height,out ReleaseWallBracket bracket)
    {
        bracket=default;float length=delta.Length();
        if(!Rc3HostStepPolicy.StepLength(length)||!SampleBodyBox.Point(root)||
            !float.IsFinite(height)||height<=0||height>4||boxes.IsEmpty||faces.IsEmpty||
            boxes.Length>ReleaseWallPolicy.MaxBoxes||faces.Length>ReleaseWallPolicy.MaxFaces||
            boxes.Length*faces.Length>ReleaseWallPolicy.MaxPairs)return false;
        foreach(var box in boxes)if(!box.Supported)return false;
        Vector2 wish=delta/length;
        for(int i=0;i<faces.Length;i++)
        {
            var f=faces[i];int axis=ReleaseWallPolicy.Axis(f);
            // Reuse the existing exact-coordinate finite relief contract.
            if(axis<0||f.A[axis]!=f.B[axis]||f.A[axis]!=f.C[axis]||
                !ReleaseWallPolicy.Bracket(root,wish,height,f,axis,out var near,out var beyond))continue;
            double plane=f.A[axis];
            int side=near[axis]>plane+Margin?1:near[axis]<plane-Margin?-1:0;
            if(side==0||side*((double)root[axis]-plane)<=Margin||
                side*((double)beyond[axis]-plane)>=-Margin||side*(double)delta[axis]>=-Margin*.1)continue;
            bool contact=false;double shift=0;
            foreach(var box in boxes)
            {
                var at=BodyBoxSweep.Classify(new(root,root),box,f);
                if(at==EnvelopeContact.Invalid)return false;
                // Exclude tolerance-only touching. At least one box must
                // actually span the plane and contact the finite triangle.
                contact|=at==EnvelopeContact.InitialContact&&
                    box.Lo[axis]<plane-Margin&&box.Hi[axis]>plane+Margin;
                shift=Math.Max(shift,side>0?plane-box.Lo[axis]:box.Hi[axis]-plane);
            }
            if(!contact)continue;
            // One candidate per chord: do not retry other escape sides after
            // an ambiguous or opposed contact. No constant actor radius.
            shift+=2*Margin;
            if(shift<=0||shift>MaxWitness)return false;
            Vector3 witness=root;witness[axis]=(float)((double)root[axis]+side*shift);
            Vector3 retreat=root;retreat[axis]=(float)((double)root[axis]+side*Math.Min(shift,length));
            if(witness==root||retreat==root||!SampleBodyBox.Point(witness))return false;
            // Mathematical scope only, not a live world identity. The
            // source owner separately validates all native/scene identities.
            var scope=new DeclaredFiniteScope(new(1,1,1),1,0,1);
            Span<DeclaredFinitePart> parts=stackalloc DeclaredFinitePart[boxes.Length];
            Span<DeclaredFiniteFace> barriers=stackalloc DeclaredFiniteFace[faces.Length];
            for(int j=0;j<boxes.Length;j++)
                parts[j]=new(scope,(uint)j+1,1,FinitePartRole.Body,boxes[j],boxes[j],0);
            for(int j=0;j<faces.Length;j++)
                barriers[j]=new(scope,(uint)j+1,2,FiniteFaceRole.BarrierCandidate,faces[j],faces[j],0);
            int budget=boxes.Length+faces.Length+64*boxes.Length*faces.Length;
            var clear=new DeclaredClearWitness(scope,witness);
            var outward=DeclaredOverlapRecoveryReference.Review(scope,root,retreat,clear,parts,barriers,0,budget);
            if(outward.Kind!=DeclaredRecoveryKind.FiniteRelief||outward.Improving<=0||outward.NewPairs!=0)return false;
            var inward=DeclaredOverlapRecoveryReference.Review(scope,root,root+new Vector3(delta,0),clear,parts,barriers,0,budget);
            if(inward.Kind!=DeclaredRecoveryKind.Inward||inward.Inward<=0)return false;
            bracket=new(i,near,beyond,near,beyond,witness);
            return true;
        }
        return false;
    }
}
#endif
