using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CompoundSweepFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Compound sweep: "+why);}
        // EFP-6B.3A save root and WOK faces 37/38/57 (float coordinates).
        // Shapes below are synthetic regression probes, NOT saved live poses.
        Vector3 root=new(141.5623779296875f,44.114688873291016f,4.199999809265137f);
        Vector3 a=new(140,44,7.2f),b=new(145,44,7.2f),c=new(145,44,4.2f),
            d=new(143.2237f,44,4.2f),e=new(140,44,4.2f);
        SpatialTriangle[] wall=[new(9,90,37,new(a,b,c),0),new(9,90,38,new(d,e,a),0),
            new(9,90,57,new(c,d,a),0)];
        var rev=new GeometryRevision(1,2,1);
        var store=new CameraSpatialStore(1,2,new(138,40,2),new(148,49,9));
        Expect(store.Reset(rev,wall,GeometryGap.Material),"wall inventory");
        ActorPartEnvelope[] expected=[new(1,10,ActorPartRole.Body,root,1),new(2,11,ActorPartRole.Attachment,root,1),
            new(3,12,ActorPartRole.Attachment,root,1)];
        ActorCompoundPart Part(uint owner,uint id,ActorAttachmentKind kind,float z)=>
            new(owner,id,kind,owner==1?0u:1u,owner==1?0u:4u,"fixture","probe",null,false,
                Matrix4x4.Identity,1,1,1,1,new(root+new Vector3(-.04f,-.16f,z),
                    root+new Vector3(.04f,.08f,z+.1f),true),0);
        ActorCompoundPart[] rows=[Part(1,10,ActorAttachmentKind.DirectBody,.04f),
            Part(2,11,ActorAttachmentKind.ComposedPiece,.6f),
            Part(3,12,ActorAttachmentKind.IndependentAttachment,1.1f)];
        ActorCompoundSample Read()=>ActorCompoundSample.Create(1,root,expected,rows,10,0)!;
        Vector3 eye=root+new Vector3(0,-.025f,1.6f);
        Vector3[] corners=[eye+new Vector3(-.06f,-.14f,-.05f),eye+new Vector3(.06f,-.14f,-.05f),
            eye+new Vector3(.06f,-.14f,.05f),eye+new Vector3(-.06f,-.14f,.05f)];
        Expect(CameraEnvelope.TryCreate(eye,corners,out var camera),"synthetic projection");
        var scratch=new SpatialTriangle[32];
        CompoundSweepResult Run(ActorCompoundSample s,NativeRootChord chord,int budget=65536)=>
            CompoundSweepReference.Review(store,rev,1,s,camera,chord,scratch,budget);
        var frozen=new FrozenActor(rev,Read(),Vector2.UnitY);
        var scope=new DeclaredFiniteScope(rev,1,0,1);
        var host=new NativeRootChord(root+Vector3.UnitY,root-Vector3.UnitY);
        FiniteIntervalResult Body(FrozenActor pose,NativeRootChord path,int budget=65536)=>
            FrozenSceneReview.Body(store,scope,pose,Vector2.UnitY,path,scratch,budget);
        var body=Body(frozen,host);
        Expect(body.Kind==FiniteIntervalKind.PotentialContact&&body.Start==0&&body.End==0&&
            body.Swept==(FiniteContactRole.BodyBarrier|FiniteContactRole.EquipmentBarrier)&&
            body.Work<=65536&&body.Gaps!=0,"host sweep independent of overlapping client origin");
        Expect(Body(frozen with { Facing=Vector2.UnitX },host).Kind==FiniteIntervalKind.Unknown,"changed facing");
        Expect(Body(frozen with { Revision=default },host).Kind==FiniteIntervalKind.Unknown,"foreign pose");
        Expect(Body(frozen,host with { End=root+Vector3.UnitZ }).Kind==FiniteIntervalKind.Unknown,"changed floor");
        Expect(Body(frozen,host,2).Kind==FiniteIntervalKind.Unknown,"body budget");
        Expect(camera.TryTranslate(Vector3.UnitY,out var previous),"previous camera");
        var eyePlan=camera.ReviewEye(store,rev,eye+Vector3.UnitY,previous,scratch,65536);
        Expect(eyePlan.Kind==EyeConstraint.Limited&&eyePlan.Position.Y>44.14f&&eyePlan.Work<=65536,
            $"indexed near plane {eyePlan}");
        Expect(previous.ReviewEye(store,rev,eye+Vector3.UnitY,camera,scratch,65536).Kind==
            EyeConstraint.TransitionBlocked,"previous-only obstruction");
        Expect(camera.ReviewEye(store,rev,eye+Vector3.UnitY,previous,scratch.AsSpan(0,1),65536).Kind==
            EyeConstraint.Unknown,"truncated eye query");
        var retreat=SampledFiniteMovement.Review(store,rev,Read(),camera,root+Vector3.UnitY,
            root+Vector3.UnitY,scratch,65536);
        Expect(retreat.Slide.Kind==DeclaredSlideKind.InitialContact&&
            retreat.Recovery is { Kind:DeclaredRecoveryKind.FiniteRelief }&&
            retreat.Recovery.Value.End==root+Vector3.UnitY&&!retreat.NativeAuthority&&
            retreat.Blockers==ActorRuntimeEligibility.HardBlockers,
            "sampled scene to finite recovery");
        Expect(retreat.Candidates==3&&retreat.Work>0&&retreat.Work<=65536,"shared bounded candidate inventory");
        var noWitness=SampledFiniteMovement.Review(store,rev,Read(),camera,root+Vector3.UnitY,
            null,scratch,65536);
        Expect(noWitness.Slide.Kind==DeclaredSlideKind.InitialContact&&noWitness.Recovery==null,
            "no manufactured escape witness");
        Expect(SampledFiniteMovement.Review(store,rev,Read(),camera,root+Vector3.UnitZ,null,scratch,65536)
            .Slide.Kind==DeclaredSlideKind.Unknown,"no slope/vertical assumption");
        Expect(SampledFiniteMovement.Review(store,rev,Read(),camera,root+Vector3.UnitY,null,scratch,1)
            .Slide.Kind==DeclaredSlideKind.Unknown,"shared budget failure");
        var stationary=Run(Read(),new(root,root));
        Expect(stationary.Kind==CompoundReviewKind.PotentialContact&&stationary.CameraEndOverlap&&
            stationary.Contacts==(CompoundContact.Camera|CompoundContact.Direct|CompoundContact.Composed|CompoundContact.Independent),"saved root stationary candidate hits");
        Vector3[] away=[eye+new Vector3(-.06f,.14f,-.05f),eye+new Vector3(.06f,.14f,-.05f),
            eye+new Vector3(.06f,.14f,.05f),eye+new Vector3(-.06f,.14f,.05f)];
        Expect(CameraEnvelope.TryCreate(eye,away,out var awayCamera),"camera away from saved wall");
        var cameraOnly=CameraTranslationReference.Review(store,rev,awayCamera,Vector3.Zero,0,scratch,65536);
        var equipmentContact=CompoundSweepReference.Review(store,rev,1,Read(),awayCamera,new(root,root),scratch,65536);
        Expect(cameraOnly.Kind==CameraTranslationKind.Requested&&cameraOnly.RequestedContact==EnvelopeContact.Clear&&
            equipmentContact.Contacts==(CompoundContact.Direct|CompoundContact.Composed|CompoundContact.Independent),
            "camera candidate absence independent of body and equipment contacts");
        var chord=Run(Read(),new(root+Vector3.UnitY,root));
        Expect(chord.Kind==CompoundReviewKind.PotentialContact&&chord.Contacts==stationary.Contacts,"translated contact");
        Expect(Run(Read(),new(root,root+Vector3.UnitY)).Kind==CompoundReviewKind.Unknown,"wrong final root");
        Expect(Run(Read(),new(root,root),1).Kind==CompoundReviewKind.Unknown,"budget");
        rows[2]=rows[2] with { Bounds=default };
        Expect(Body(frozen with { Sample=Read() },host).Kind==FiniteIntervalKind.Unknown,"missing attachment");
        var partial=Run(Read(),new(root,root));
        Expect(partial.Kind==CompoundReviewKind.Incomplete&&partial.Missing==1&&
            (partial.Contacts&CompoundContact.Camera)!=0,"partial not clear");
        rows[2]=Part(3,12,ActorAttachmentKind.IndependentAttachment,1.1f);
        Expect(CameraEnvelope.TryCreate(eye+Vector3.UnitY,new[]{corners[0]+Vector3.UnitY,corners[1]+Vector3.UnitY,
            corners[2]+Vector3.UnitY,corners[3]+Vector3.UnitY},out var safeCamera),"clear camera");
        for(int i=0;i<rows.Length;i++)
            rows[i]=rows[i] with { Bounds=new(rows[i].Bounds.Lo+Vector3.UnitY,rows[i].Bounds.Hi+Vector3.UnitY,true) };
        var clear=CompoundSweepReference.Review(store,rev,1,Read(),safeCamera,new(root,root),scratch,65536);
        Expect(clear.Kind==CompoundReviewKind.NoCandidateContact&&clear.Gaps!=0,"candidate absence only");
        var crossing=CompoundSweepReference.Review(store,rev,1,Read(),safeCamera,new(root-2*Vector3.UnitY,root),scratch,65536);
        Expect(crossing.Kind==CompoundReviewKind.PotentialContact&&!crossing.CameraEndOverlap&&
            (crossing.Contacts&CompoundContact.Camera)!=0,"between clear endpoints");
        var advance=SampledFiniteMovement.Review(store,rev,Read(),safeCamera,root-2*Vector3.UnitY,
            null,scratch,65536);
        Expect(advance.Slide.Kind==DeclaredSlideKind.Prefix&&advance.Slide.End.Y<root.Y&&
            advance.Slide.End.Y>root.Y-1&&advance.Recovery==null&&!advance.NativeAuthority,
            "actual compound bounds to finite prevention candidate");
        store.Invalidate();
        Expect(Body(frozen,host).Kind==FiniteIntervalKind.Unknown&&
            camera.ReviewEye(store,rev,eye,previous,scratch,65536).Kind==EyeConstraint.Unknown,"retired inventory");
        Expect(SampledFiniteMovement.Review(store,rev,Read(),safeCamera,root,null,scratch,65536)
            .Slide.Kind==DeclaredSlideKind.Unknown,"stale finite world");
        Expect(Run(Read(),new(root,root)).Kind==CompoundReviewKind.Unknown,"stale");
        Console.WriteLine($"EFP_COMPOUND_SWEEP_REFERENCE_PASS ({n} assertions, sampled final-pose counterfactual only)");
    }
}
