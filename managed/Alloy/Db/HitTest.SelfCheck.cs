using System;
using System.Diagnostics;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;
#if CX_CONTACT_CAPTURE
using CX.Services.WorldCollision;
#endif

namespace CX.Alloy.Db;

/// <summary>The off-device checks: the hit test's gates, its ordering, its <c>CHitInfo</c> fill, the spatial
/// index's change-driven maintenance, and the pick cost over a synthetic area. Engine-free and GL-free, so
/// <c>run-demo.sh</c> runs all of it in the stub host.</summary>
public static unsafe partial class HitTestCheck
{
    /// <summary>Objects in the micro-benchmark's synthetic area, and rays cast at it. A few thousand objects
    /// is the heaviest measured area's order (ADR 0028 sizes the tables at ~3k gobs).</summary>
    internal const int BenchObjects = 3000, BenchRays = 2000;

    /// <summary>Microseconds per cast the benchmark measured, for the live comparison against the engine's
    /// own (<c>HitProbe</c>). Zero until <see cref="Run"/> has run.</summary>
    public static double BenchUsPerPick { get; private set; }

    /// <summary>Refuse once the SEAM is running. The fixture allocates records in the real tables, so a live
    /// session is the danger; a scene record is the discriminator, since the seam creates one per
    /// <c>NewCAurScene</c> and the game has none until it starts. It deliberately does NOT require the tables
    /// to be empty -- <see cref="Fixture.Tear"/> frees exactly the records it made and nothing else.</summary>
    private static bool Empty(ExtenderLog log, string what)
    {
        if (SceneDb.Scenes.Live == 0) return true;
        log.Always($"HitTest.{what}: REFUSED -- the seam is live ({SceneDb.Scenes.Live} scene(s), "
                 + $"{SceneDb.Objects.Live} object(s)) and the fixture writes to the real tables. "
                 + "Run it at boot, or /alloy hitbench before a scene exists.");
        return false;
    }

    /// <summary><c>/alloy hitbench</c>: re-measure the cast now. Deferred to the next period line rather
    /// than run from the chat command's own thread, so the measurement is not taken from inside whatever
    /// the command handler is holding.</summary>
    public static void BenchArm() => _benchArmed = true;
    private static bool _benchArmed;

    /// <summary>Called once per period by <see cref="HitTestService"/>: runs an armed benchmark.</summary>
    internal static void Pump(ExtenderLog log)
    {
        if (!_benchArmed) return;
        _benchArmed = false;
        Bench(log);
    }

    public static void Run(ExtenderLog log)
    {
        bool ok = true;
        if (!Empty(log, "SelfCheck")) return;
        ok &= Primitives(log);
        ok &= GuiPick(log);
        ok &= Grid(log);
        ok &= Recycle(log);
        ok &= ReMark(log);
        ok &= Scene(log);
        ok &= MergedHead(log);
        ok &= ThroughWater(log);
        ok &= OneWalkmeshPerCell(log);
#if CX_CONTACT_CAPTURE
        ok &= CameraGeometry(log);
        ok &= CameraDrawCoverage(log);
        ok &= CameraObstacleCoverage(log);
#endif
        ok &= Bench(log);
        log.Info(ok ? "HitTest.SelfCheck: passed" : "HitTest.SelfCheck: see failures above");
    }

#if CX_CONTACT_CAPTURE
    // Explicit CI entrypoint: the full real scene database, not console doubles.
    public static bool RunCameraGeometryReview()
    {
        var log = new ExtenderLog { Tap = Console.WriteLine };
        return Empty(log, "CameraGeometryReview") && DbSceneSelfCheck.RunPublicationEvidence(log) && CameraGeometry(log) && CameraDrawCoverage(log) && CameraObstacleCoverage(log) && CameraIntegratedCoverage(log) && CameraInventoryCoverage(log) && CameraRuntimeCoverage(log) && CameraSpatialCoverage(log) && CameraSpatialUpdateCoverage(log) && ActorPoseCoverage(log) && PosedSkinCoverage(log) && DbAnim.IntegratedTemporalCheck(log) && DbAnim.ExecutedRigidCheck(log) && DbAnim.ExecutedGraftCheck(log) && DbAnim.NamedStitchedInfluenceCheck(log) && CommonAnchorCoverage(log) && SceneMutationCoverage(log) && ProductionFoundationCoverage(log) && FirstPersonPicks(log);
    }

    // Real table lifecycle and draw scan; native pointers below are inert
    // identity sentinels, never dereferenced or passed to engine functions.
    private static bool CameraIntegratedCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        DbId cam=default;
        nint oldBodyFacade=SceneDb.ObjFacade[w.Creature.Index];
        try
        {
            var door=Fixture.CameraWall(w.Scene,new(600,0,1),true,HitTest.ClassDoor,false);
            cam=DbCamera.Create(default);
            if (cam.IsNull) return Fail(log,"integrated camera allocation");
            SceneDb.CamFacade[cam.Index]=4;
            SceneDb.CamScene[cam.Index]=w.Scene;
            SceneDb.CamFollow[cam.Index]=w.Creature;
            SceneDb.ObjFacade[w.Creature.Index]=5;
            var obs=new CameraObservation(w.Scene.Value,w.Creature.Value,cam.Value,4,100);
            var id=new CameraNativeIdentity(obs,1,2,3,4,5,6,7,Vector3.Zero);
            var centre=new Vector3(600,0,1);
            var lo=centre-new Vector3(1); var hi=centre+new Vector3(1);
            var lens=Matrix4x4.CreatePerspectiveFieldOfView(1,1,.1f,100);
            var gl=Matrix4x4.Identity; gl.M33=2; gl.M43=-1; lens*=gl;
            var a=new CameraProjectionSample(centre,Matrix4x4.CreateTranslation(-centre),lens);
            var end=centre+new Vector3(.1f,0,0);
            var b=new CameraProjectionSample(end,Matrix4x4.CreateTranslation(-end)*
                Matrix4x4.CreateRotationY(.5f),lens);
            var req=new CameraReferenceRequest(obs,a,b,0,CameraProjectionPath.LinearNearAndSlopes);
            var pipeline=new CameraIntegratedReference(23);
            CameraIntegratedReview Run() => pipeline.Review(req,lo,hi,()=>id);
            bool Unknown(CameraIntegratedReview r,int count) =>
                r.Count==count && r.Decision.Kind==CameraReferenceKind.GeometryUnknown &&
                r.Decision.GeometryReason==GeometrySweepReason.Incomplete &&
                (r.Gaps&(GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material))==
                (GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material);
            var first=Run();
            int part=SceneDb.ObjPartFirst[door.Index];
            var moved=SceneDb.PartWorld[part]; moved.Translation+=new Vector3(0,10,0);
            SceneDb.PartWorld[part]=moved; // deliberately no dirty mark
            var second=Run();
            if (!Unknown(first,12) || !Unknown(second,0) ||
                second.Decision.Revision.Revision!=first.Decision.Revision.Revision+1)
                return Fail(log,$"integrated recapture first={first} second={second}");
            int reads=0;
            // Same identity and same tick, but actual triangle values change
            // after the first capture. No dirty flag is set.
            var original=moved; original.Translation-=new Vector3(0,10,0);
            var mutation=pipeline.Review(req,lo,hi,()=>
            {
                if (++reads==4) SceneDb.PartWorld[part]=original;
                return id;
            });
            if (mutation.Decision.Kind!=CameraReferenceKind.Refused ||
                !mutation.Gaps.HasFlag(GeometryGap.Transform))
                return Fail(log,"integrated unmarked mid-review mutation");
            SceneDb.PartWorld[part]=moved;
            reads=0;
            var marked=pipeline.Review(req,lo,hi,()=>
            {
                if (++reads==4) SceneDb.Parts.Mark(part,Dirty.Xform);
                return id;
            });
            if (marked.Decision.Kind!=CameraReferenceKind.Refused)
                return Fail(log,"integrated marked mutation with equal geometry");
            if (!Unknown(Run(),0)) return Fail(log,"mutation recovery");
            log.Info("EFP_DYNAMIC_MUTATION_SELFCHECK_PASS (unmarked geometry, marked equal geometry, fresh recovery)");
            reads=0;
            var refused=pipeline.Review(req,lo,hi,()=>++reads==4 ?
                id with { Observation=obs with { Tick=101 } } : id);
            if (refused.Decision.Kind!=CameraReferenceKind.Refused || reads!=4)
                return Fail(log,"integrated final observation mismatch");
            reads=0;
            var late=pipeline.Review(req,lo,hi,()=>++reads==5 ?
                id with { Observation=obs with { Tick=101 } } : id);
            if (late.Decision.Kind!=CameraReferenceKind.Refused || reads!=5)
                return Fail(log,"integrated post-recapture observation mismatch");
            log.Info("EFP_POST_RECAPTURE_LIFETIME_SELFCHECK_PASS");
            SceneDb.CamFollow[cam.Index]=default;
            if (Run().Decision.Kind!=CameraReferenceKind.Refused)
                return Fail(log,"integrated camera follow mismatch");
            SceneDb.CamFollow[cam.Index]=w.Creature;
            // Retire a real camera row then reuse its slot and facade value.
            DbId retired=cam;
            SceneDb.CamFacade[cam.Index]=0;
            DbCamera.Destroy(cam); cam=DbCamera.Create(default);
            if (cam.IsNull || cam.Index!=retired.Index || cam==retired)
                return Fail(log,"integrated camera generation fixture");
            SceneDb.CamFacade[cam.Index]=4;
            SceneDb.CamScene[cam.Index]=w.Scene;
            SceneDb.CamFollow[cam.Index]=w.Creature;
            if (Run().Decision.Kind!=CameraReferenceKind.Refused)
                return Fail(log,"integrated recycled camera accepted");
            obs=obs with { Camera=cam.Value }; id=id with { Observation=obs };
            req=req with { Observation=obs };
            if (!Unknown(Run(),0)) return Fail(log,"integrated fresh identity recovery");
            log.Info("EFP_INTEGRATED_REFERENCE_SELFCHECK_PASS (real scene, unmarked recapture, final tick, follow mismatch, recycled camera, no authorization)");
            return true;
        }
        finally
        {
            if (SceneDb.Cameras.Valid(cam))
            {
                SceneDb.CamFacade[cam.Index]=0;
                SceneDb.CamFollow[cam.Index]=default;
                DbCamera.Destroy(cam);
            }
            SceneDb.ObjFacade[w.Creature.Index]=oldBodyFacade;
            Fixture.Tear();
        }
    }

    private static bool CommonAnchorCoverage(ExtenderLog log)
    {
        var scene=Fixture.NewScene();
        try
        {
            var pos=new Vector3(32,16,2);
            var actor=Fixture.CameraWall(scene,pos,true,HitTest.ClassCharacter,false);
            var piece=Fixture.CameraWall(scene,pos,true,0,false);
            var item=Fixture.CameraWall(scene,pos,true,0,false);
            int ap=SceneDb.ObjPartFirst[actor.Index],gp=SceneDb.ObjPartFirst[piece.Index],
                ip=SceneDb.ObjPartFirst[item.Index],g=piece.Index,o=item.Index;
            SceneDb.SetAttachTo(g,actor);SceneDb.SetAttachPart(g,ap);
            SceneDb.ObjSeamFlags[g]|=(uint)SeamFlag.Composed;
            SceneDb.ObjAttachMode[g]=0;
            SceneDb.SetAttachTo(o,actor);SceneDb.SetAttachPart(o,gp);
            SceneDb.ObjAttachMode[o]=0;
            SceneDb.ObjScale[g]=2;
            SceneDb.ObjWorld[g]=SceneDb.PartWorld[gp]=DbAnim.Build(2,Quaternion.Identity,pos);
            SceneDb.PartPos[gp]=new Vector3(1,0,0);
            SceneDb.PartWorld[gp]=DbAnim.Build(1,Quaternion.Identity,SceneDb.PartPos[gp])*SceneDb.ObjWorld[g];
            SceneDb.ObjPos[o]=SceneDb.PartWorld[gp].Translation;
            SceneDb.ObjWorld[o]=SceneDb.PartWorld[ip]=DbAnim.Build(1,Quaternion.Identity,SceneDb.ObjPos[o]);
            SceneDb.PartPos[ip]=new Vector3(0,3,0);
            SceneDb.PartWorld[ip]=DbAnim.Build(1,Quaternion.Identity,SceneDb.PartPos[ip])*SceneDb.ObjWorld[o];
            var id=SceneDb.Parts.IdAt(ip);
            int work=0;
            if(!DbAnim.TryCommonAnchor(scene,actor,id,ref work,1000,out var sample)||
                sample.Links.Length!=5||sample.Links[1].Kind!=CommonAnchorLinkKind.IndependentRider||
                sample.Links[1].Parent!=actor.Value||sample.Links[1].Anchor!=SceneDb.Parts.IdAt(gp).Value||
                sample.Links[3].Kind!=CommonAnchorLinkKind.GraftedPiece||
                sample.Relative.Translation!=new Vector3(2,3,0)||sample.Relative.M11!=1)
                return Fail(log,"common anchor graft and independent scale");
            // Same-value reattachment is a mutation, not proof of lifetime.
            long revision=DbAnim.AttachmentRevision;
            SceneDb.SetAttachPart(o,gp);
            if(AttachmentContinuity.Same(revision,DbAnim.AttachmentRevision))
                return Fail(log,"attachment same-slot revision");
            revision=DbAnim.AttachmentRevision;
            DbAnim.SetVisualScale(actor,1,0);
            if(AttachmentContinuity.Same(revision,DbAnim.AttachmentRevision))
                return Fail(log,"visual scale setter revision");
            revision=DbAnim.AttachmentRevision;
            SceneDb.SetAttachTo(o,actor);
            if(AttachmentContinuity.Same(revision,DbAnim.AttachmentRevision))
                return Fail(log,"attachment parent replay revision");
            log.Info("EFP_ATTACHMENT_PROVENANCE_SCENE_SELFCHECK_PASS (actual anchor and scale setters, same-value mutation refusal)");
            // Actual rigid arena, rather than the fixture's authored box.
            int recipe=DrawRecipe.FlagsForCheck(RecipeFlag.None),range=-1;
            try
            {
                range=MeshArena.Acquire(SceneDb.PartMeshDef[ip]!);
                if(recipe<0||range<0)return Fail(log,"rigid interval resources");
                DrawRecipe.RangeForCheck(recipe,range);SceneDb.PartRecipe[ip]=recipe;
                work=0;
                if(!DbAnim.TryRigidLocalRadius(id,ref work,1000,out var rigid)||
                    rigid.Radius<1)return Fail(log,"effective rigid radius");
                var locals=new System.Collections.Generic.Dictionary<uint,PoseRangeLink>
                {
                    [SceneDb.Parts.IdAt(ap).Value]=new(actor.Value,SceneDb.Parts.IdAt(ap).Value,0,0,new(0,1)),
                    [SceneDb.Parts.IdAt(gp).Value]=new(piece.Value,SceneDb.Parts.IdAt(gp).Value,0,0,new(1,1)),
                    [id.Value]=new(item.Value,id.Value,0,0,new(3,1))
                };
                var scales=new System.Collections.Generic.Dictionary<uint,DeclaredAttachmentRange>
                {
                    [piece.Value]=new(piece.Value,actor.Value,SceneDb.Parts.IdAt(ap).Value,0,true,2),
                    [item.Value]=new(item.Value,actor.Value,SceneDb.Parts.IdAt(gp).Value,0,false,1)
                };
                if(!DbAnim.TryDeclaredAnchorRadius(actor,sample,rigid.Radius,1,locals,scales,
                    ref work,1000,out double bound)||bound<5+rigid.Radius||bound>5+rigid.Radius+.00001)
                    return Fail(log,"declared independent scale reset");
                var bone=new SkinInfluenceChain(0,item.Value,new[]{id.Value},Matrix4x4.Identity,rigid.Radius);
                if(!DbAnim.TryDeclaredCrossInfluence(actor,bone,sample,1,locals,scales,ref work,1000,out double b)||
                    b!=bound)return Fail(log,"declared cross owner influence");
                scales[item.Value]=scales[item.Value] with { Anchor=SceneDb.Parts.IdAt(ap).Value };
                if(DbAnim.TryDeclaredAnchorRadius(actor,sample,rigid.Radius,1,locals,scales,
                    ref work,1000,out _))return Fail(log,"stale declared anchor");
                scales.Clear();
                if(DbAnim.TryDeclaredAnchorRadius(actor,sample,rigid.Radius,1,locals,scales,
                    ref work,1000,out _))return Fail(log,"missing continuous attachment range");
                work=0;
                if(DbAnim.TryRigidLocalRadius(id,ref work,1,out _))return Fail(log,"rigid range budget");
                log.Info("EFP_ATTACHMENT_INTERVAL_SCENE_SELFCHECK_PASS (rigid arena, declared graft and rider gains, cross-owner influence, stale and missing refusal)");
            }
            finally
            {
                SceneDb.PartRecipe[ip]=-1;
                if(recipe>=0){DrawRecipe.RangeForCheck(recipe,-1);DrawRecipe.ReleaseForCheck(recipe);}
                if(range>=0)MeshArena.Release(range);
            }
            work=0;SceneDb.ObjAttachMode[o]=SceneDb.AttachNoOrientation;
            if(DbAnim.TryCommonAnchor(scene,actor,id,ref work,1000,out _))return Fail(log,"unsupported orientation");
            SceneDb.ObjAttachMode[o]=0;work=0;
            if(DbAnim.TryCommonAnchor(scene,actor,id,ref work,1,out _))return Fail(log,"common anchor budget");
            work=0;
            if(DbAnim.TryCommonAnchor(scene,actor,id,ref work,1000,out _,
                ()=>SceneDb.SetAttachPart(o,ap)))return Fail(log,"unmarked anchor replacement");
            SceneDb.SetAttachPart(o,gp);
            work=0;
            if(DbAnim.TryCommonAnchor(scene,actor,id,ref work,1000,out _,
                ()=>SceneDb.TouchPart(ip,Dirty.Anim)))return Fail(log,"marked anchor observation");
            SceneDb.SetAttachTo(g,item);work=0;
            if(DbAnim.TryCommonAnchor(scene,actor,id,ref work,1000,out _))return Fail(log,"attachment cycle");
            SceneDb.SetAttachTo(g,actor);
            log.Info("EFP_COMMON_ANCHOR_SELFCHECK_PASS (graft-owned anchor, independent scale, replacement, marked change, mode and cycle refusal, no authorization)");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    private static bool SceneMutationCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        try
        {
            var actor=Fixture.CameraWall(w.Scene,new(595,0,1),true,HitTest.ClassCharacter,false);
            var item=Fixture.CameraWall(w.Scene,new(596,0,1),true,0,false);
            var door=Fixture.CameraWall(w.Scene,new(600,0,1),true,HitTest.ClassDoor,false);
            Fixture.CameraWall(w.Scene,new(604,0,1),true);
            int anchor=SceneDb.ObjPartFirst[actor.Index],o=item.Index;
            SceneDb.SetAttachTo(o,actor);SceneDb.SetAttachPart(o,anchor);
            ActorAttachmentEvidence Read()=>ActorAttachmentPolicy.Observe(w.Scene,actor,item);
            if(Read().Kind!=ActorAttachmentKind.IndependentAttachment||Read().Anchor!=SceneDb.Parts.IdAt(anchor))
                return Fail(log,"attachment anchor");
            SceneDb.ObjSeamFlags[o]|=(uint)SeamFlag.Composed;
            if(Read().Kind!=ActorAttachmentKind.ComposedPiece)return Fail(log,"composed piece");
            SceneDb.ObjSeamFlags[o]&=~(uint)SeamFlag.Composed;
            SceneDb.HitObjClass[o]|=HitTest.ClassEffect;
            if(Read().Kind!=ActorAttachmentKind.EffectAttachment)return Fail(log,"effect attachment");
            SceneDb.HitObjClass[o]&=unchecked((byte)~HitTest.ClassEffect);
            var lo=new Vector3(598,-2,-1);var hi=new Vector3(610,2,3);
            var owner=new SceneSpatialReference(92,w.Scene,lo,hi);
            var rev=owner.Refresh();
            var output=new SpatialTriangle[32];
            var q=owner.Query(rev,lo,hi,output,10000);
            if(rev==default||q.Kind!=SpatialQueryKind.Candidates||q.Count!=24)
                return Fail(log,"mutation initial");
            int p=SceneDb.ObjPartFirst[door.Index];
            var m=SceneDb.PartWorld[p];m.Translation+=new Vector3(8,0,0);SceneDb.PartWorld[p]=m;
            var next=owner.Refresh();
            if(next==default||next==rev||owner.LastRebuilt!=1)
                return Fail(log,"observed unmarked shard delta");
            if(owner.Query(rev,lo,hi,output,10000).Kind!=SpatialQueryKind.Stale)
                return Fail(log,"old revision");
            q=owner.Query(next,new(607,-1,0),new(609,1,2),output,10000);
            if(q.Kind!=SpatialQueryKind.Candidates||q.Count!=12)return Fail(log,"moved geometry");
            SceneDb.TouchPart(p,Dirty.Anim);
            if(owner.Query(next,lo,hi,output,10000).Kind!=SpatialQueryKind.Stale)
                return Fail(log,"automatic marked retirement");
            next=owner.Refresh();
            if(next==default||owner.LastRebuilt!=CameraSpatialStore.PartitionCount)
                return Fail(log,"recovery baseline");
            if(owner.Refresh(()=>SceneDb.TouchPart(p,Dirty.Anim))!=default)
                return Fail(log,"mutation during refresh");
            SceneDb.SetAttachPart(o,SceneDb.ObjPartFirst[door.Index]);
            if(Read().Kind!=ActorAttachmentKind.Unknown)return Fail(log,"wrong anchor owner");
            log.Info("EFP_SCENE_MUTATION_POLICY_SELFCHECK_PASS (observed shard delta, marked retirement, recovery, attachment provenance, no authorization)");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    private static bool PosedSkinCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        int range=-1,slot=-1,recipe=-1,part=-1;
        try
        {
            var actor=Fixture.CameraWall(w.Scene,new(600,0,1),true,HitTest.ClassCharacter,false);
            part=SceneDb.ObjPartFirst[actor.Index];
            var model=SceneDb.PartModel[part]!;
            var mesh=SceneDb.PartMeshDef[part]!;
            var skin=new SkinDef { Bones=new uint[mesh.Positions.Length],Weights=new Vector4[mesh.Positions.Length],
                BoneNodesAreMap=true,BoneNodes=new[]{1},BindRotation=new[]{Quaternion.Identity},
                BindTranslation=new[]{new Vector3(2,0,0)} };
            Array.Fill(skin.Bones,1u);Array.Fill(skin.Weights,new Vector4(1,0,0,0));
            range=MeshArena.Acquire(mesh,skin);
            slot=AlloyRenderer.DbAllocBone();
            recipe=DrawRecipe.FlagsForCheck(RecipeFlag.Skinned);
            if(range<0||slot<0||recipe<0)return Fail(log,"skin fixture resources");
            DrawRecipe.RangeForCheck(recipe,range);
            SceneDb.PartRecipe[part]=recipe;SceneDb.PartBoneBase[part]=slot*AlloyRenderer.BoneCount;
            model.Nodes[0].Kind=NodeKind.Skin;model.Nodes[0].Skin=skin;
            ref var palette=ref AlloyRenderer.DbBoneStage(slot);
            for(int i=0;i<AlloyRenderer.BoneCount;i++)palette[i]=Matrix4x4.Identity;
            palette[1]=Matrix4x4.CreateTranslation(2,0,0);
            int skinWork=0;var partId=SceneDb.Parts.IdAt(part);
            AlloyRenderer.NoteDbBoneSolved(slot,partId.Value);
            if(!DbAnim.TrySkinInfluenceChains(partId,ref skinWork,65536,out var chain)||
                chain.Chains.Length!=1||chain.Chains[0].Slot!=1||
                chain.Chains[0].Owner!=actor.Value||chain.Chains[0].Parts.Length!=1||
                chain.Chains[0].Parts[0]!=partId.Value||chain.Published||chain.WeightUpper<1)
                return Fail(log,"actual skin influence chain and fresh stage");
            int declaredWork=0;
            if(!DbAnim.TryCommonAnchor(w.Scene,actor,partId,ref declaredWork,1000,out var common))
                return Fail(log,"skin common actor root");
            var links=new System.Collections.Generic.Dictionary<uint,PoseRangeLink>
            { [partId.Value]=new(actor.Value,partId.Value,0,0,new(0,1)) };
            if(!DbAnim.TryDeclaredLocalInfluence(actor,chain.Chains[0],common,links,ref declaredWork,1000,out double radius)||
                radius<chain.Chains[0].BindRadius)
                return Fail(log,"declared skin influence range assembly");
            links[partId.Value]=links[partId.Value] with { Missing=1 };
            if(DbAnim.TryDeclaredLocalInfluence(actor,chain.Chains[0],common,links,ref declaredWork,1000,out _))
                return Fail(log,"missing animation channel refusal");
            log.Info("EFP_POSED_INTERVAL_SCENE_SELFCHECK_PASS (effective arena, sampled common anchor, declared local range, missing channel refusal)");
            skinWork=0;
            if(DbAnim.TrySkinInfluenceChains(partId,ref skinWork,1,out _))
                return Fail(log,"skin chain work cap");
            var compoundResources=new System.Collections.Generic.List<ActorPoseReference.SkinIdentity>();
            var observed=ActorPoseReference.CaptureStable(w.Scene,actor,out var gaps,evidence:compoundResources);
            if(observed.Length!=1||MathF.Abs(observed[0].Center.X-602)>.001f||
                (gaps&GeometryGap.DrawBounds)!=0||gaps==GeometryGap.None)
                return Fail(log,"skin mirror sampled bounds");
            var compound=ActorPoseReference.CaptureCompound(w.Scene,actor,observed,compoundResources,gaps);
            if(compound==null||compound.Actor!=actor.Value||compound.Numeric!=1||compound.Direct!=1||
                !compound.Parts[0].Skin||compound.Parts[0].Bounds.Lo.X>601.5f||
                compound.Parts[0].Bounds.Hi.X<602.5f||compound.Gaps==GeometryGap.None)
                return Fail(log,$"actual skin compound numeric producer present={compound!=null} numeric={compound?.Numeric} direct={compound?.Direct} range_generation={(compoundResources.Count==1?compoundResources[0].RangeGeneration:-1)} gaps={compound?.Gaps} bounds={(compound!=null&&compound.Parts.Length==1?compound.Parts[0].Bounds.ToString():"unavailable")}");
            log.Info("EFP_COMPOUND_SKIN_PRODUCER_PASS (effective arena and observed palette, sampled only)");
            AlloyRenderer.DbBonePublish();
            skinWork=0;
            if(!DbAnim.TrySkinInfluenceChains(partId,ref skinWork,65536,out var published)||
                !published.Published||!published.Palette.CurrentPublished||
                published.Palette.PreviousWrite!=published.Palette.Write)
                return Fail(log,"fresh CPU publication and seeded history");
            // Actual retirement and immediate LIFO allocation of the same slot.
            var old=published.Palette;
            AlloyRenderer.DbFreeBone(slot);
            slot=AlloyRenderer.DbAllocBone();
            if(slot<0||slot*AlloyRenderer.BoneCount!=SceneDb.PartBoneBase[part])
                return Fail(log,"actual palette recycle");
            ref var recycled=ref AlloyRenderer.DbBoneStage(slot);
            for(int i=0;i<AlloyRenderer.BoneCount;i++)recycled[i]=Matrix4x4.Identity;
            recycled[1]=Matrix4x4.CreateTranslation(2,0,0);
            if(AlloyRenderer.TryDbBoneEvidence(SceneDb.PartBoneBase[part],partId.Value,out _))
                return Fail(log,"unsolved recycled palette");
            AlloyRenderer.NoteDbBoneSolved(slot,partId.Value);
            skinWork=0;
            if(!DbAnim.TrySkinInfluenceChains(partId,ref skinWork,65536,out var fresh)||
                fresh.Published||fresh.Palette.Allocation==old.Allocation)
                return Fail(log,"recycled equal matrix must not inherit publication");
            AlloyRenderer.DbBonePublish();
            if(!AlloyRenderer.TryDbBoneEvidence(SceneDb.PartBoneBase[part],partId.Value,out var current)||
                !current.CurrentPublished||current.PreviousWrite!=current.Write||current==old)
                return Fail(log,"recycled first publication history");
            // A same-value solve changes write identity, then publishes with
            // the preceding write as history (not an inferred frame time).
            ref var same=ref AlloyRenderer.DbBoneStage(slot);
            same[1]=Matrix4x4.CreateTranslation(2,0,0);
            AlloyRenderer.NoteDbBoneSolved(slot,partId.Value);
            if(!AlloyRenderer.TryDbBoneEvidence(SceneDb.PartBoneBase[part],partId.Value,out var pending)||
                pending.CurrentPublished||pending.Write==current.Write)
                return Fail(log,"same-value solve is unpublished");
            AlloyRenderer.DbBonePublish();
            if(!AlloyRenderer.TryDbBoneEvidence(SceneDb.PartBoneBase[part],partId.Value,out var next)||
                !next.CurrentPublished||next.PreviousWrite!=current.Write||next.Publication==current.Publication)
                return Fail(log,"next CPU publication history");
            var identical=ActorPoseReference.CaptureStable(w.Scene,actor,out var lifeGaps,()=>
            {
                ref var equal=ref AlloyRenderer.DbBoneStage(slot);
                equal[1]=Matrix4x4.CreateTranslation(2,0,0);
                AlloyRenderer.NoteDbBoneSolved(slot,partId.Value);
            });
            if(identical.Length!=0||(lifeGaps&GeometryGap.Transform)==0)
                return Fail(log,"equal geometry write revision refusal");
            log.Info("EFP_PALETTE_LIFETIME_SCENE_SELFCHECK_PASS (actual slot recycling, CPU publication, seeded and subsequent history, same-value refusal)");
            var stale=ActorPoseReference.CaptureStable(w.Scene,actor,out var staleGaps,()=>
            {
                ref var changed=ref AlloyRenderer.DbBoneStage(slot);
                changed[1]=Matrix4x4.CreateTranslation(3,0,0);
                AlloyRenderer.NoteDbBoneSolved(slot,partId.Value);
            });
            if(stale.Length!=0||(staleGaps&GeometryGap.Transform)==0)return Fail(log,"unmarked palette recapture");
            skinWork=0;
            if(DbAnim.TrySkinInfluenceChains(partId,ref skinWork,65536,out _))
                return Fail(log,"skin chain stale palette refusal");
            log.Info("EFP_SKIN_INFLUENCE_CHAIN_SELFCHECK_PASS (actual arena slot, bind, full part handle, fresh stage, budget and stale refusal)");
            stale=ActorPoseReference.CaptureStable(w.Scene,actor,out staleGaps,
                ()=>SceneDb.TouchPart(part,Dirty.Anim));
            if(stale.Length!=0||(staleGaps&GeometryGap.Transform)==0)return Fail(log,"marked equal pose");
            log.Info("EFP_POSED_SKIN_SCENE_SELFCHECK_PASS (arena weights, DB palette, unmarked and marked mutation, no authorization)");
            return true;
        }
        finally
        {
            if(part>=0){SceneDb.PartRecipe[part]=-1;SceneDb.PartBoneBase[part]=-1;}
            if(recipe>=0){DrawRecipe.RangeForCheck(recipe,-1);DrawRecipe.ReleaseForCheck(recipe);}
            if(slot>=0)AlloyRenderer.DbFreeBone(slot);
            if(range>=0)MeshArena.Release(range);
            Fixture.Tear();
        }
    }

    private static bool ActorPoseCoverage(ExtenderLog log)
    {
        // The picking fixture deliberately omits draw meshes. A positive
        // whole-scene geometry review needs its own composed scene.
        var scene=Fixture.NewScene();
        try
        {
            var actor=Fixture.CameraWall(scene,new(600,0,1),true,HitTest.ClassCharacter,false);
            var item=Fixture.CameraWall(scene,new(602,0,1),true,0,false);
            SceneDb.ObjAttachTo[item.Index]=actor;
            var wall=Fixture.CameraWall(scene,new(605,0,1),true);
            var lo=new Vector3(597,-4,-3);var hi=new Vector3(610,4,5);
            var start=ActorPoseReference.Capture(scene,actor,out var gaps);
            if(start.Length!=2)return Fail(log,"actor pose body/attachment inventory");
            int p=SceneDb.ObjPartFirst[item.Index];
            var m=SceneDb.PartWorld[p];m.Translation+=new Vector3(4,0,0);SceneDb.PartWorld[p]=m;
            var end=ActorPoseReference.Capture(scene,actor,out var finalGaps);
            var scan=CameraDrawReference.ScanObstacles(scene,lo,hi);
            var entries=new SpatialTriangle[scan.Triangles.Length];
            for(int i=0;i<entries.Length;i++)
            {
                var t=scan.Triangles[i];
                if(t.Object!=wall)return Fail(log,"actor entered world obstacles");
                entries[i]=new(t.Object.Value,t.Part.Value,t.Index,t.Triangle,t.Evidence);
            }
            var rev=new GeometryRevision(72,scene.Value,1);
            var store=new CameraSpatialStore(rev.Session,rev.Scene,lo,hi);
            if(entries.Length!=12||!store.Reset(rev,entries,scan.Gaps))return Fail(log,"actor world");
            var key=new ActorPoseKey(rev.Session,rev.Scene,actor.Value,1,1);
            var review=ActorClearanceReference.Review(store,rev,key,key with { Pose=2 },start,end,
                gaps|finalGaps,true,new SpatialTriangle[32],10000);
            if(review.Contact!=ActorContact.AttachmentImpact||review.Gaps==GeometryGap.None)
                return Fail(log,"actor posed attachment sweep");
            // Actual scene adapter, declared linear fixture trajectories.
            // No live interval is inferred from the captured endpoints.
            var spatial=new SceneSpatialReference(73,scene,lo,hi);
            var revision=spatial.Refresh();
            if(revision==default)return Fail(log,"coordinated geometry world");
            var actualSample=ActorPoseReference.CaptureStable(scene,actor,out var sampledGaps);
            if(actualSample.Length!=2)return Fail(log,"coordinated geometry pose");
            var scratch=new SpatialTriangle[32];
            var point=spatial.ReviewActorSample(revision,actor.Value,actualSample,sampledGaps,scratch,10000);
            if((point.Contact&ActorContact.Unknown)!=0||point.Gaps==GeometryGap.None)
                return Fail(log,$"coordinated geometry point contact={point.Contact} gaps={point.Gaps} work={point.Work}");
            var bounds=new ActorMotionBound[start.Length];
            for(int i=0;i<bounds.Length;i++)
            {
                var a=start[i].Center;var b=end[i].Center;
                bounds[i]=new(start[i].Object,start[i].Part,new(a,Vector3.Lerp(a,b,1f/3f),
                    Vector3.Lerp(a,b,2f/3f),b),Math.Max(start[i].Radius,end[i].Radius));
            }
            var intervalKey=key with { Session=revision.Session };
            var continuous=spatial.ReviewActorInterval(revision,intervalKey,intervalKey with { Pose=2 },
                start,end,bounds,gaps|finalGaps,scratch,10000);
            if((continuous.Contact&ActorMotionContact.PotentialAttachment)==0||
                (continuous.Contact&ActorMotionContact.Unknown)!=0||continuous.Gaps==GeometryGap.None)
                return Fail(log,$"coordinated declared attachment interval contact={continuous.Contact} gaps={continuous.Gaps} work={continuous.Work}");
            // Explicit fixture premises, not a native root readback.
            var declaration=new DeclaredEnvelopeSweep(intervalKey,new(600,0,1),new(607,0,1),
                1,1,1,true,true);
            uint[] sweepOwners={actor.Value,item.Value};
            var swept=spatial.ReviewDeclaredEnvelope(revision,declaration,sweepOwners,sampledGaps,scratch,10000);
            if(swept.Contact!=UnifiedSweepContact.PotentialImpact||swept.Gaps==GeometryGap.None)
                return Fail(log,$"declared scene envelope sweep {swept.Contact} {swept.QueryKind} {swept.Gaps}");
            // Actual sampled scene envelopes, stationary chord plus a
            // declared translating fixture. No claim of actual motion.
            var chordParts=new ChordPart[actualSample.Length];
            for(int i=0;i<chordParts.Length;i++)
                chordParts[i]=new(actualSample[i],actualSample[i].Role==ActorPartRole.Body?ChordPartRole.Body:ChordPartRole.Rider);
            var stationary=new NativeRootChord(new(600,0,1),new(600,0,1));
            var observed=spatial.ReviewObservedChord(revision,actor.Value,stationary,chordParts,sampledGaps,scratch,10000);
            if(observed.Contact==ChordContact.Unknown||observed.Parts!=2||observed.Gaps==GeometryGap.None)
                return Fail(log,$"observed chord scene sample {observed.Contact} gaps={observed.Gaps}");
            var translating=new NativeRootChord(new(603,0,1),new(607,0,1));
            var declaredParts=new ChordPart[]{
                new(new(actor.Value,actualSample[0].Part,ActorPartRole.Body,new(607,0,1),.25),ChordPartRole.Body),
                new(new(item.Value,actualSample[1].Part,ActorPartRole.Attachment,new(607,3,1),.25),ChordPartRole.Rider)};
            var crossing=spatial.ReviewObservedChord(revision,actor.Value,translating,declaredParts,sampledGaps,scratch,10000);
            if((crossing.Contact&ChordContact.BodyImpact)==0||(crossing.Contact&ChordContact.Unknown)!=0)
                return Fail(log,$"observed chord scene crossing {crossing.Contact} gaps={crossing.Gaps}");
            SceneDb.TouchPart(p,Dirty.Anim);
            if(spatial.ReviewObservedChord(revision,actor.Value,stationary,chordParts,sampledGaps,scratch,10000).Contact!=ChordContact.Unknown)
                return Fail(log,"observed chord stale world");
            if(spatial.ReviewDeclaredEnvelope(revision,declaration,sweepOwners,sampledGaps,scratch,10000).QueryKind
                !=SpatialQueryKind.Stale)return Fail(log,"stale declared envelope sweep");
            var stale=spatial.ReviewActorInterval(revision,intervalKey,intervalKey with { Pose=2 },
                start,end,bounds,gaps|finalGaps,scratch,10000);
            if(stale.Contact!=ActorMotionContact.Unknown)return Fail(log,"coordinated stale interval");
            // A missing draw mesh OUTSIDE the regional query must not be
            // silently discarded by the whole-scene inventory gate.
            Fixture.CameraWall(scene,new(620,0,1),true,includeDraw:false);
            var incomplete=spatial.Refresh();
            if(incomplete==default)return Fail(log,"coordinated incomplete world refresh");
            var missing=spatial.ReviewActorSample(incomplete,actor.Value,actualSample,sampledGaps,scratch,10000);
            if(missing.Contact!=ActorContact.Unknown||(missing.Gaps&GeometryGap.DrawBounds)==0)
                return Fail(log,$"coordinated missing draw contact={missing.Contact} gaps={missing.Gaps}");
            if(spatial.ReviewDeclaredEnvelope(incomplete,declaration,sweepOwners,sampledGaps,scratch,10000).Contact
                !=UnifiedSweepContact.Unknown)return Fail(log,"incomplete world declared envelope");
            if(spatial.ReviewObservedChord(incomplete,actor.Value,stationary,chordParts,sampledGaps,scratch,10000).Contact!=ChordContact.Unknown)
                return Fail(log,"observed chord incomplete world");
            log.Info("EFP_OBSERVED_CHORD_WORLD_SELFCHECK_PASS (actual sampled scene adapter, declared chord crossing, stale and incomplete refusal)");
            log.Info("EFP_DECLARED_ENVELOPE_WORLD_SELFCHECK_PASS (actual world adapter, declared linear sweep, stale and incomplete refusal)");
            log.Info("EFP_COORDINATED_GEOMETRY_SCENE_SELFCHECK_PASS (real sampled actor, declared attachment interval, stale revision, missing draw refused, no authorization)");
            log.Info("EFP_ACTOR_POSE_SELFCHECK_PASS (composed rigid body, attached mesh, moved attachment, no native authorization)");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    // Real scene DB, real recipe/arena, synthetic geometry. No native
    // executable, no renderer submission and no assertion of runtime solidity.
    private static bool FirstPersonPicks(ExtenderLog log)
    {
        var scene=Fixture.NewScene();
        try
        {
            Vector3 eye=new(600,0,1);
            var target=Fixture.CameraWall(scene,eye+4*Vector3.UnitX,true,HitTest.ClassCharacter,false);
            var wall=Fixture.CameraWall(scene,eye+2*Vector3.UnitX,true);
            var q=HitQuery.Pick(scene,eye+.1f*Vector3.UnitX,eye+6*Vector3.UnitX);
            if(!HitTest.Cast(q,out var hit)||hit.Obj!=target||!HitTest.WorldPickOccluded(q,hit,eye))
                return Fail(log,"ordinary box pick should pass through the static render mesh, pixel visibility should block");
            q.BoxExpand=new Vector3(2.5f);
            if(!HitTest.Cast(q,out hit)||hit.Obj!=target||!HitTest.WorldPickOccluded(q,hit,eye))
                return Fail(log,"expanded box crossing wall");
            q.BoxOnly=false;
            if(HitTest.WorldPickOccluded(q,hit,eye))return Fail(log,"unrelated triangle test");
            q.BoxOnly=true;q.BoxExpand=default;
            SceneDb.HitObjClass[target.Index]=0;
            q.From=eye+3*Vector3.UnitX;
            if(!HitTest.Cast(q,out hit)||!HitTest.WorldPickOccluded(q,hit,eye))
                return Fail(log,"obstruction before near plane");
            if(HitTest.WorldPickOccluded(q,hit,q.From))return Fail(log,"visible prop");
            Fixture.Move(wall,eye+2*Vector3.UnitX+Vector3.UnitY);
            Fixture.CameraWall(scene,eye+2*Vector3.UnitX-Vector3.UnitY,true);
            if(HitTest.WorldPickOccluded(q,hit,eye))return Fail(log,"open doorway");
            Fixture.Move(wall,eye+2*Vector3.UnitX);
            SceneDb.PartAlpha[SceneDb.ObjPartFirst[wall.Index]]=0;
            if(HitTest.WorldPickOccluded(q,hit,eye))return Fail(log,"invisible wall");
            // Eye inside a closed mesh sees only the back of the exit
            // face. A single forward PolyHit misses it.
            int part=SceneDb.ObjPartFirst[wall.Index];
            SceneDb.PartAlpha[part]=1;
            Fixture.Move(wall,eye);
            if(!HitTest.WorldPickOccluded(q,hit,eye))return Fail(log,"reverse-facing wall");
            Fixture.Move(wall,eye+5*Vector3.UnitX);
            if(HitTest.WorldPickOccluded(q,hit,eye))return Fail(log,"wall behind prop");
            log.Info("FIRST_PERSON_PIXEL_OCCLUSION_PASS");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    private static bool ProductionFoundationCoverage(ExtenderLog log)
    {
        var scene=Fixture.NewScene();DbId tile=default;
        try
        {
            Vector3 root=new(600,0,1);
            var actor=Fixture.CameraWall(scene,root,true,HitTest.ClassCharacter,false);
            var wall=Fixture.CameraWall(scene,root+new Vector3(1.4f,0,0),true,half:1);
            var floor=Fixture.PhysicalFloor(scene,root+new Vector3(0,0,-2));
            int ap=SceneDb.ObjPartFirst[actor.Index],fp=SceneDb.ObjPartFirst[floor.Index];
            var model=SceneDb.ObjModel[actor.Index]!;
            int recipe=DrawRecipe.Intern(model,0,plan:false);
            if(recipe<0||DrawRecipe.Range(recipe)<0)return Fail(log,"production compound arena");
            DrawRecipe.Assign(ap,recipe);
            var mesh=SceneDb.PartModel[fp]!.Nodes[0].Mesh!;
            tile=SceneDb.Tiles.Alloc();
            if(tile.IsNull)return Fail(log,"production physical tile slot");
            int ti=tile.Index;
            SceneDb.TileScene[ti]=scene;SceneDb.TileObj[ti]=floor;
            SceneDb.TileModel[ti]=SceneDb.ObjModel[floor.Index];
            SceneDb.TileIsBorder[ti]=false;SceneDb.TileGridX[ti]=60;SceneDb.TileGridY[ti]=0;
            SceneDb.TileOrient[ti]=0;
            var lo=new Vector3(597,-4,-3);var hi=new Vector3(604,4,5);
            var world=new SceneSpatialReference(95,scene,lo,hi);
            var revision=world.Refresh(physical:true);
            var physical=world.Physical;
            if(revision==default||!physical.Observed||physical.Faces!=2||physical.SurfaceIds!=1||
                physical.MissingTiles!=0||physical.ExactDrawMatches!=0||physical.Gaps==GeometryGap.None)
                return Fail(log,$"production walkmesh observation {physical}");
            var resources=new System.Collections.Generic.List<ActorPoseReference.SkinIdentity>();
            var parts=ActorPoseReference.CaptureStable(scene,actor,out var gaps,evidence:resources);
            if(parts.Length!=1)return Fail(log,"production actor inventory");
            var sample=ActorPoseReference.CaptureCompound(scene,actor,parts,resources,gaps);
            if(sample==null||sample.Numeric!=1||sample.Direct!=1||sample.Root!=root||
                sample.Parts[0].Bounds.Lo.X>599.5f||sample.Parts[0].Bounds.Hi.X<600.5f||
                sample.Parts[0].Part!=SceneDb.Parts.IdAt(ap).Value||
                sample.Parts[0].Recipe!=recipe||sample.Gaps==GeometryGap.None)
                return Fail(log,"production compound rigid numeric producer");
            var repeat=ActorPoseReference.CaptureCompound(scene,actor,parts,resources,gaps);
            if(repeat==null||!sample.Same(repeat))return Fail(log,"production compound repeat");
            Vector3 eye=root+new Vector3(.1f,0,0);
            Span<Vector3> near=stackalloc Vector3[4] { eye+new Vector3(.6f,-.15f,-.15f),
                eye+new Vector3(.6f,.15f,-.15f),eye+new Vector3(.6f,.15f,.15f),
                eye+new Vector3(.6f,-.15f,.15f) };
            if(!CameraEnvelope.TryCreate(eye,near,out var camera))return Fail(log,"production projection");
            var scratch=new SpatialTriangle[64];
            var hit=world.ReviewCompound(revision,actor.Value,sample,camera,new(root,root),scratch,65536);
            if(hit.Kind!=CompoundReviewKind.PotentialContact||!hit.CameraEndOverlap||
                hit.Contacts!=(CompoundContact.Camera|CompoundContact.Direct)||hit.Gaps==GeometryGap.None)
                return Fail(log,$"production integrated compound {hit}");
            Span<Vector3> shortNear=stackalloc Vector3[4] { eye+new Vector3(.125f,-.0625f,-.0625f),
                eye+new Vector3(.125f,.0625f,-.0625f),eye+new Vector3(.125f,.0625f,.0625f),
                eye+new Vector3(.125f,-.0625f,.0625f) };
            if(!CameraEnvelope.TryCreate(eye,shortNear,out var shortCamera))return Fail(log,"camera translation projection");
            var pose=new FrozenActor(revision,sample,Vector2.UnitX);
            var interval=new DeclaredFiniteScope(revision,actor.Value,0,1);
            var bodyPlan=world.ReviewFrozenBody(interval,pose,Vector2.UnitX,
                new(root-Vector3.UnitX,root),scratch,65536);
            if(bodyPlan.Kind!=FiniteIntervalKind.PotentialContact||bodyPlan.Start!=0||
                bodyPlan.End!=FiniteContactRole.BodyBarrier)return Fail(log,$"frozen host interval {bodyPlan}");
            if(!shortCamera.TryTranslate(Vector3.UnitX,out var desired))return Fail(log,"desired eye");
            var constrained=world.ReviewEye(revision,desired,eye,shortCamera,scratch,65536);
            if(constrained.Kind!=EyeConstraint.Limited||constrained.Position.X<=eye.X||
                constrained.Position.X>=root.X+.4f)return Fail(log,$"indexed camera {constrained}");
            var cameraOnly=world.ReviewCameraTranslation(revision,shortCamera,Vector3.Zero,0,scratch,65536);
            var bodyOnly=world.ReviewCompound(revision,actor.Value,sample,shortCamera,new(root,root),scratch,65536);
            if(cameraOnly.Kind!=CameraTranslationKind.Requested||bodyOnly.Contacts!=CompoundContact.Direct||
                cameraOnly.Blockers==0)return Fail(log,$"camera and body independence {cameraOnly} {bodyOnly}");
            var cameraSlide=world.ReviewCameraTranslation(revision,shortCamera,new(1,1,0),0,scratch,65536);
            if(cameraSlide.Kind!=CameraTranslationKind.Tangent||cameraSlide.Delta!=Vector3.UnitY)
                return Fail(log,$"scene camera translation {cameraSlide}");
            // Same DB world, declared matrix path: stationary eye, lens
            // enlargement alone reaches the wall. No body query involved.
            var view=Matrix4x4.CreateTranslation(-eye)*Matrix4x4.CreateRotationY(MathF.PI*.5f);
            Matrix4x4 Lens(float n)=>new(2,0,0,0,0,2,0,0,0,0,-(100+n)/(100-n),-1,
                0,0,-200*n/(100-n),0);
            var narrow=new CameraProjectionSample(eye,view,Lens(.125f));
            var wide=new CameraProjectionSample(eye,view,Lens(.5f));
            var reserve=world.ReviewCameraView(revision,narrow,narrow,CameraViewPath.AllAnglesLinearLensScale,0,scratch,65536);
            var expansion=world.ReviewCameraView(revision,narrow,wide,CameraViewPath.AllAnglesLinearLensScale,0,scratch,65536);
            if(reserve.Kind!=CameraViewSweepKind.NoCandidateContact||expansion.Kind!=CameraViewSweepKind.PotentialContact||
                reserve.Blockers==0)return Fail(log,$"camera view reserve {reserve} {expansion}");
            if(world.ReviewSlide(revision,actor.Value,sample,camera,root+Vector3.UnitY,scratch,65536).Kind
                !=ContactSlideKind.InitialContact)return Fail(log,"slide initial overlap deferred");
            var relief=world.ReviewRelief(revision,actor.Value,sample,camera,root-Vector3.UnitX,
                root-Vector3.UnitX,scratch,65536);
            if(relief.Kind!=ContactReliefKind.Improving||relief.End!=root-Vector3.UnitX||
                relief.Improving<2||relief.Gaps==GeometryGap.None)
                return Fail(log,$"scene contact relief {relief}");
            if(world.ReviewRelief(revision,actor.Value,sample,camera,root-Vector3.UnitX,
                root+new Vector3(.125f,0,0),scratch,65536).Kind!=ContactReliefKind.Inward)
                return Fail(log,"scene inward contact");
            log.Info("EFP_CONTACT_RELIEF_SCENE_PASS (real sampled camera and body, declared witness only)");
            Fixture.Move(wall,root+new Vector3(1.8f,.4f,0));
            revision=world.Refresh(physical:true);
            var slide=world.ReviewSlide(revision,actor.Value,sample,camera,root+new Vector3(1,1,0),scratch,65536);
            if(slide.Kind!=ContactSlideKind.Tangent||slide.End!=root+Vector3.UnitY||
                (slide.RequestedContacts&CompoundContact.Camera)==0||slide.Gaps==GeometryGap.None)
                return Fail(log,$"scene contact slide {slide}");
            log.Info("EFP_CONTACT_SLIDE_SCENE_PASS (real sampled scene and compound, reference only)");
            // Change only an authored surface ID, not any transform/mark.
            // The two physical observations must no longer agree.
            int original=mesh.Faces[0].Surface;
            var unstable=world.Refresh(()=>mesh.Faces[0].Surface=7,physical:true);
            if(world.Physical.Observed)return Fail(log,"production changed surface accepted");
            mesh.Faces[0].Surface=original;
            var fresh=world.Refresh(physical:true);
            if(fresh==default||!world.Physical.Observed||world.Physical.SurfaceIds!=1)
                return Fail(log,"production fresh physical observation");
            SceneDb.TouchPart(ap,Dirty.Anim);
            if(world.Physical.Observed)return Fail(log,"production stale physical summary");
            if(world.ReviewCompound(fresh,actor.Value,sample,camera,new(root,root),scratch,65536).Kind
                !=CompoundReviewKind.Unknown)return Fail(log,"production stale compound");
            if(world.ReviewEye(revision,desired,eye,shortCamera,scratch,65536).Kind!=EyeConstraint.Unknown||
                world.ReviewFrozenBody(interval,pose,Vector2.UnitX,new(root,root),scratch,65536).Kind!=FiniteIntervalKind.Unknown)
                return Fail(log,"retired body or eye review");
            if(world.ReviewCameraTranslation(fresh,shortCamera,Vector3.UnitY,0,scratch,65536).Kind
                !=CameraTranslationKind.Unknown)return Fail(log,"production stale camera translation");
            if(world.ReviewCameraView(fresh,narrow,wide,CameraViewPath.AllAnglesLinearLensScale,0,scratch,65536).Kind
                !=CameraViewSweepKind.Unknown)return Fail(log,"production stale view");
            log.Info("EFP_CAMERA_VIEW_SWEEP_SCENE_PASS (sampled draw geometry, declared lens and all-angle reserve, stale refused)");
            log.Info("EFP_CAMERA_TRANSLATION_SCENE_PASS (sampled draw geometry, camera independent of body, stale refused)");
            log.Info("EFP_PRODUCTION_FOUNDATION_SCENE_PASS (tile AABB, effective rigid arena, integrated camera/body, changed surface and stale revision refused, no authorization)");
            return true;
        }
        finally
        {
            if(SceneDb.Tiles.Valid(tile))
            {
                SceneDb.TileObj[tile.Index]=default;SceneDb.TileModel[tile.Index]=null;
                SceneDb.TileScene[tile.Index]=default;SceneDb.Tiles.Free(tile);
            }
            Fixture.Tear();
        }
    }

    private static bool CameraSpatialUpdateCoverage(ExtenderLog log)
    {
        // The picking fixture omits draw meshes; the regional owner audits
        // the entire scene. Use an isolated composed draw inventory.
        var scene=Fixture.NewScene();DbId camera=default;
        try
        {
            var door=Fixture.CameraWall(scene,new(600,0,1),true,HitTest.ClassDoor,false);
            Fixture.CameraWall(scene,new(604,0,1),true);
            var body=Fixture.CameraWall(scene,new(602,0,1),true,HitTest.ClassCharacter,false);
            camera=DbCamera.Create(default);
            if(camera.IsNull)return Fail(log,"trajectory camera");
            SceneDb.CamScene[camera.Index]=scene;SceneDb.CamFollow[camera.Index]=body;
            var lo=new Vector3(598,-2,-1); var hi=new Vector3(610,2,3);
            SpatialTriangle[] Capture(out GeometryGap gaps)
            {
                var scan=CameraDrawReference.ScanObstacles(scene,lo,hi);
                gaps=scan.Gaps;
                var items=new SpatialTriangle[scan.Triangles.Length];
                for(int i=0;i<items.Length;i++)
                {
                    var t=scan.Triangles[i];
                    items[i]=new(t.Object.Value,t.Part.Value,t.Index,t.Triangle,t.Evidence);
                }
                return items;
            }
            var r=new GeometryRevision(43,scene.Value,1);
            var store=new CameraSpatialStore(r.Session,r.Scene,lo,hi);
            var initial=Capture(out var gaps);
            if(initial.Length!=24||!store.Reset(r,initial,gaps))return Fail(log,"spatial update initial");
            var owner=new SceneSpatialReference(44,scene,lo,hi);
            var observed=owner.Refresh();
            var before=SceneMutationStamp.Read();long sync=HitFeed.SyncFolds;
            var folded=CameraDrawReference.ScanFoldedObstacles(scene,lo,hi);
            var foldedOwner=new SceneSpatialReference(45,scene,lo,hi);
            var foldedRevision=foldedOwner.Refresh(foldedOnly:true);
            if(folded.Triangles.Length!=initial.Length||foldedRevision==default||
                SceneMutationStamp.Read()!=before||HitFeed.SyncFolds!=sync||
                (foldedOwner.ObservedGaps&GeometryGap.SceneInventory)==0)
                return Fail(log,"folded-only spatial sample changed source or lost coverage gaps");
            var blockers=FinalViewReview.Assess(true,true,foldedRevision,foldedOwner.ObservedGaps,2,65537);
            if((blockers&(FinalViewBlocker.NativeUnattested|FinalViewBlocker.GeometryIncomplete|
                FinalViewBlocker.TimeBudget|FinalViewBlocker.AllocationBudget))!=
                (FinalViewBlocker.NativeUnattested|FinalViewBlocker.GeometryIncomplete|
                FinalViewBlocker.TimeBudget|FinalViewBlocker.AllocationBudget))
                return Fail(log,"final view blockers lost");
            if((FinalViewReview.Assess(false,false,default,0,0,0)&
                (FinalViewBlocker.Association|FinalViewBlocker.Submission|FinalViewBlocker.SpatialMissing))!=
                (FinalViewBlocker.Association|FinalViewBlocker.Submission|FinalViewBlocker.SpatialMissing))
                return Fail(log,"missing final view evidence");
            log.Info("EFP_FOLDED_SPATIAL_REFERENCE_PASS (real DB, no picking sync, explicit authority blockers)");
            var motions=new DeclaredObstacleMotion[initial.Length];
            for(int i=0;i<initial.Length;i++)
            {
                var f=initial[i];var t=f.Triangle;
                Vector3 delta=f.Object==door.Value?new(8,0,0):Vector3.Zero;
                motions[i]=new(f,new(t.A+delta,t.B+delta,t.C+delta),ObstacleMotionPath.LinearVertices);
            }
            Vector3 eye=new(602,0,1);
            const float near=.0625f,far=100;
            var projection=new CameraProjectionSample(eye,Matrix4x4.CreateTranslation(-eye),
                new(2,0,0,0,0,2,0,0,0,0,-(far+near)/(far-near),-1,0,0,-2*far*near/(far-near),0));
            var declared=new DeclaredCameraAnimation(new(44,scene.Value,0x7fffffffu,1,1),
                new(eye,eye,eye,eye),new(0,0,0,0,false,0),projection,projection,0,0);
            var relativeScratch=new SpatialTriangle[64];
            var relative=owner.ReviewCameraRelative(observed,declared,1,2,motions,relativeScratch,65536);
            if(relative.Kind!=RelativeSweepKind.PotentialContact||relative.MovingContacts<=0||
                relative.FixedContacts!=0||relative.Blockers==0)return Fail(log,$"relative scene {relative}");
            if(owner.ReviewCameraRelative(observed,declared,1,2,motions.AsSpan(1),relativeScratch,65536).Kind
                !=RelativeSweepKind.Unknown)return Fail(log,"relative missing face");
            var key=new CoordinatedKey(1,2,3,4,44);
            CoordinatedDriveReview drive=default;
            if(!drive.Input(key,1,CoordinatedIntent.Active))return Fail(log,"trajectory input");
            var frame=new RenderSnapshot.Frame { Index=RenderSnapshot.FrameSeq,ViewCount=2 };
            frame.Views[0]=new() { Scene=scene,Camera=camera,World=true,Perspective=true,
                CamPos=eye,View=projection.View,Proj=projection.Projection };
            frame.Views[1]=frame.Views[0];
            var scope=new CameraTrajectoryScope(key,1,observed,body.Value,camera.Value,
                frame.Index,Environment.CurrentManagedThreadId,1,2);
            var animation=declared with { Key=declared.Key with { Actor=body.Value } };
            var combined=owner.ReviewCameraTrajectory(scope,drive,animation,frame,eye,motions,relativeScratch,65536);
            if(combined.Kind!=CameraTrajectoryKind.ReserveContact||combined.Views!=2||
                combined.Relative.MovingContacts<=0||combined.EnforcementEnabled)return Fail(log,$"trajectory scene {combined}");
            frame.Views[1].Proj.M11+=.125f;
            if(owner.ReviewCameraTrajectory(scope,drive,animation,frame,eye,motions,relativeScratch,65536).Gaps
                !=CameraTrajectoryGap.FinalView)return Fail(log,"second world view mismatch");
            frame.Views[1]=frame.Views[0];
            SceneDb.CamFollow[camera.Index]=default;
            if(owner.ReviewCameraTrajectory(scope,drive,animation,frame,eye,motions,relativeScratch,65536).Kind
                !=CameraTrajectoryKind.Unknown)return Fail(log,"trajectory follow mismatch");
            SceneDb.CamFollow[camera.Index]=body;
            log.Info("EFP_CAMERA_TRAJECTORY_SCENE_PASS (real frame records, declared motion, all views and follow checked)");
            int p=SceneDb.ObjPartFirst[door.Index];
            var m=SceneDb.PartWorld[p]; m.Translation+=new Vector3(8,0,0);
            SceneDb.PartWorld[p]=m; // deliberately unmarked; recapture supplies the delta
            var fresh=Capture(out gaps);
            int shard=CameraSpatialStore.PartitionFor(door.Value);
            var replacement=Array.FindAll(fresh,t=>CameraSpatialStore.PartitionFor(t.Object)==shard);
            var n=r with { Revision=2 };
            if(!store.Apply(r,n,new[]{new SpatialPartitionUpdate(shard,replacement)},gaps)||
                store.LastRebuilt!=1)return Fail(log,"spatial update door");
            var output=new SpatialTriangle[24];
            var q=store.Query(n,lo,hi,output,1000);
            if(q.Kind!=SpatialQueryKind.Candidates||q.Count!=fresh.Length)
                return Fail(log,"spatial update fresh count");
            foreach(var t in fresh)
                if(!output.AsSpan(0,q.Count).Contains(t))return Fail(log,"spatial update fresh identity");
            q=store.Query(n,new(599,-1,0),new(601,1,2),output,1000);
            if(q.Kind!=SpatialQueryKind.Candidates||q.Count!=0)return Fail(log,"spatial update old door");
            q=store.Query(n,new(607,-1,0),new(609,1,2),output,1000);
            if(q.Kind!=SpatialQueryKind.Candidates||q.Count!=12)return Fail(log,"spatial update moved door");
            var updated=owner.Refresh();
            if(updated==default||owner.ReviewCameraRelative(observed,declared,1,2,motions,relativeScratch,65536).Kind
                !=RelativeSweepKind.Unknown)return Fail(log,"relative stale revision");
            // Missing draw outside the region still invalidates a positive
            // whole-scene observation. Do not weaken the inventory gate.
            Fixture.CameraWall(scene,new(620,0,1),true,includeDraw:false);
            var incomplete=owner.Refresh();
            if(incomplete==default)return Fail(log,"relative missing draw refresh");
            var absent=owner.ReviewCameraRelative(incomplete,declared,1,2,motions,relativeScratch,65536);
            if(absent.Kind!=RelativeSweepKind.Unknown||(absent.Gaps&GeometryGap.DrawBounds)==0)
                return Fail(log,$"relative missing draw {absent}");
            log.Info("EFP_CAMERA_RELATIVE_SCENE_PASS (observed door faces, declared translation, missing draw and stale refused)");
            log.Info("EFP_SPATIAL_UPDATE_SCENE_SELFCHECK_PASS (unmarked door recapture, replaced shard, retained geometry)");
            return true;
        }
        finally
        {
            if(SceneDb.Cameras.Valid(camera))
            {
                SceneDb.CamFollow[camera.Index]=default;DbCamera.Destroy(camera);
            }
            Fixture.Tear();
        }
    }

    private static bool CameraSpatialCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        try
        {
            Fixture.CameraWall(w.Scene,new(600,0,1),true);
            Fixture.CameraWall(w.Scene,new(604,0,1),false);
            var lo=new Vector3(598,-2,-1); var hi=new Vector3(606,2,3);
            var scan=CameraDrawReference.ScanObstacles(w.Scene,lo,hi);
            var entries=new SpatialTriangle[scan.Triangles.Length];
            for(int i=0;i<entries.Length;i++)
            {
                var t=scan.Triangles[i];
                entries[i]=new(t.Object.Value,t.Part.Value,t.Index,t.Triangle,t.Evidence);
            }
            var rev=new GeometryRevision(42,w.Scene.Value,1);
            var index=CameraSpatialIndex.Create(rev,lo,hi,entries,scan.Gaps);
            if(index==null||entries.Length!=24)return Fail(log,"spatial source fixture");
            var buffer=new SpatialTriangle[entries.Length];
            var qlo=new Vector3(599,-1,0); var qhi=new Vector3(601,1,2);
            var q=index.Query(rev,qlo,qhi,buffer,1000);
            var direct=CameraDrawReference.ScanObstacles(w.Scene,qlo,qhi);
            if(q.Kind!=SpatialQueryKind.Candidates||q.Count!=12||
                q.Count!=direct.Triangles.Length||q.Gaps!=scan.Gaps)
                return Fail(log,"spatial regional comparison");
            foreach(var t in direct.Triangles)
                if(!buffer.AsSpan(0,q.Count).Contains(new SpatialTriangle(
                    t.Object.Value,t.Part.Value,t.Index,t.Triangle,t.Evidence)))
                    return Fail(log,"spatial lost source triangle");
            log.Info("EFP_SPATIAL_SCENE_SELFCHECK_PASS (real composed draw provenance, regional comparison, gaps preserved)");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    private static bool CameraInventoryCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        DbId tile=default,orphan=default;
        try
        {
            var wall=Fixture.CameraWall(w.Scene,new(600,0,1),true);
            int p=SceneDb.ObjPartFirst[wall.Index];
            var members=DbScene.Members(w.Scene);
            CameraSceneInventory.Result Audit()=>CameraSceneInventory.Audit(w.Scene);
            bool Has(InventoryIssue issue)=>Audit().Issues.HasFlag(issue);
            var baseline=Audit();
            bool floor=false,draw=false;
            foreach(var r in baseline.Rows)
            {
                if (r.Kind==InventoryKind.Part && r.Owner==w.Floor &&
                    r.Issues.HasFlag(InventoryIssue.Walkmesh) && r.FacesOrCount==2) floor=true;
                if (r.Kind==InventoryKind.Part && r.Owner==wall && r.DrawIndices==36) draw=true;
            }
            if (!floor || !draw || !baseline.Gaps.HasFlag(GeometryGap.SceneInventory))
                return Fail(log,"inventory draw/walkmesh separation");
            members.Add(wall);
            if (!Has(InventoryIssue.Duplicate)) return Fail(log,"inventory duplicate member");
            members.RemoveAt(members.Count-1);
            members.Remove(wall);
            if (!Has(InventoryIssue.Membership)) return Fail(log,"inventory missing member");
            members.Add(wall);
            var restored=Audit();
            SceneDb.PartEnabled[p]=false;
            if (!Has(InventoryIssue.Disabled) || restored.SameObservation(Audit()))
                return Fail(log,"inventory disabled part change");
            SceneDb.PartEnabled[p]=true;
            SceneDb.PartMerged[p]=true;
            if (!Has(InventoryIssue.Merged)) return Fail(log,"inventory merged role");
            SceneDb.PartMerged[p]=false;
            SceneDb.PartObj[p]=w.Creature;
            bool wrongOwner=Has(InventoryIssue.Owner);
            SceneDb.PartObj[p]=wall;
            if (!wrongOwner) return Fail(log,"inventory wrong part owner");
            orphan=SceneDb.Parts.Alloc();
            SceneDb.PartObj[orphan.Index]=wall;
            if (!Has(InventoryIssue.Owner)) return Fail(log,"inventory reverse owner");
            SceneDb.Parts.Free(orphan); orphan=default;
            tile=SceneDb.Tiles.Alloc();
            SceneDb.TileScene[tile.Index]=w.Scene;
            SceneDb.TileObj[tile.Index]=wall;
            SceneDb.TileModel[tile.Index]=SceneDb.ObjModel[wall.Index];
            if (Has(InventoryIssue.Tile)) return Fail(log,"inventory valid tile link");
            SceneDb.TileObj[tile.Index]=default;
            if (!Has(InventoryIssue.Tile)) return Fail(log,"inventory missing tile owner");
            log.Info("EFP_SCENE_INVENTORY_SELFCHECK_PASS (draw, walkmesh, membership, disabled, merged, owner, orphan, tile, no authorization)");
            return true;
        }
        finally
        {
            if (SceneDb.Parts.Valid(orphan)) SceneDb.Parts.Free(orphan);
            if (SceneDb.Tiles.Valid(tile))
            {
                SceneDb.TileObj[tile.Index]=default;
                SceneDb.TileModel[tile.Index]=null;
                SceneDb.TileScene[tile.Index]=default;
                SceneDb.Tiles.Free(tile);
            }
            Fixture.Tear();
        }
    }

    private static bool CameraObstacleCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        DbId equipment=default, attached=default;
        try
        {
            const float z=1;
            DbId door=Fixture.CameraWall(w.Scene,new(600,0,z),true,HitTest.ClassDoor,false);
            DbId mover=Fixture.CameraWall(w.Scene,new(620,0,z),true,statics:false);
            DbId body=Fixture.CameraWall(w.Scene,new(640,0,z),true,HitTest.ClassCharacter,false);
            equipment=Fixture.CameraWall(w.Scene,new(640,0,z),true);
            SceneDb.SetAttachTo(equipment.Index,body);
            DbId prop=Fixture.CameraWall(w.Scene,new(660,0,z),true);
            attached=Fixture.CameraWall(w.Scene,new(680,0,z),true);
            SceneDb.SetAttachTo(attached.Index,prop);
            DbId effect=Fixture.CameraWall(w.Scene,new(700,0,z),true,HitTest.ClassEffect);
            DbId water=Fixture.CameraWall(w.Scene,new(720,0,z),true);
            SceneDb.PartMeshDef[SceneDb.ObjPartFirst[water.Index]]!.RenderHint="water";
            // Picking's faded-door exclusion is not a camera exclusion.
            SceneDb.HitObjFadeAlpha[door.Index]=.1f;
            SceneDb.ObjVisible[door.Index]=false;
            SceneDb.PartAlpha[SceneDb.ObjPartFirst[door.Index]]=0;
            var tests=new[] {
                (600,door,12,CX.Services.WorldCollision.ObstacleEvidence.Door |
                    CX.Services.WorldCollision.ObstacleEvidence.MotionUnverified |
                    CX.Services.WorldCollision.ObstacleEvidence.HiddenOrFaded),
                (620,mover,12,CX.Services.WorldCollision.ObstacleEvidence.MotionUnverified),
                (640,body,0,CX.Services.WorldCollision.ObstacleEvidence.None),
                (680,attached,12,CX.Services.WorldCollision.ObstacleEvidence.MotionUnverified),
                (700,effect,12,CX.Services.WorldCollision.ObstacleEvidence.EffectModel),
                (720,water,12,CX.Services.WorldCollision.ObstacleEvidence.Water)
            };
            foreach(var (x,obj,count,expected) in tests)
            {
                var centre=new Vector3(x,0,z);
                var r=CX.Services.WorldCollision.CameraDrawReference.ScanObstacles(w.Scene,centre-new Vector3(1),centre+new Vector3(1));
                if (r.Triangles.Length!=count ||
                    (r.Gaps&(CX.Services.WorldCollision.GeometryGap.Material|CX.Services.WorldCollision.GeometryGap.Dynamic))!=
                    (CX.Services.WorldCollision.GeometryGap.Material|CX.Services.WorldCollision.GeometryGap.Dynamic))
                    return Fail(log,$"obstacle evidence count={r.Triangles.Length} expected={count} gaps={r.Gaps}");
                foreach(var t in r.Triangles)
                    if (t.Object!=obj || (t.Evidence&expected)!=expected ||
                        (t.Evidence&CX.Services.WorldCollision.ObstacleEvidence.MaterialUnverified)==0)
                        return Fail(log,$"obstacle evidence {t.Object} {t.Evidence} expected={expected}");
            }
            // A direct unmarked transform change is not a reason to reuse the
            // prior capture. Review takes a new observation even in one tick.
            var revisions=new CX.Services.WorldCollision.GeometryCaptureOwner(1);
            Vector3 centreDoor=new(600,0,z), lower=centreDoor-new Vector3(1), upper=centreDoor+new Vector3(1);
            var before=CX.Services.WorldCollision.CameraDrawReference.ReviewObstacles(revisions,w.Scene,100,
                lower,upper,centreDoor,centreDoor,.1);
            int part=SceneDb.ObjPartFirst[door.Index];
            var moved=SceneDb.PartWorld[part];
            moved.Translation+=new Vector3(0,10,0);
            SceneDb.PartWorld[part]=moved;
            var after=CX.Services.WorldCollision.CameraDrawReference.ReviewObstacles(revisions,w.Scene,100,
                lower,upper,centreDoor,centreDoor,.1);
            if (before.Count!=12 || after.Count!=0 || before.Revision.Scene!=w.Scene.Value ||
                after.Revision.Revision!=before.Revision.Revision+1 ||
                before.Sweep.Kind!=CX.Services.WorldCollision.GeometrySweepKind.Unknown ||
                after.Sweep.Kind!=CX.Services.WorldCollision.GeometrySweepKind.Unknown)
                return Fail(log,"obstacle reference capture reused stale geometry or certified incomplete world");
            log.Info("EFP_GEOMETRY_RECAPTURE_SELFCHECK_PASS (unmarked transform, new revision, no authorization)");
            log.Info("EFP_OBSTACLE_EVIDENCE_SELFCHECK_PASS (faded door, mover, character attachment, world attachment, effect, water)");
            return true;
        }
        finally
        {
            if (SceneDb.Objects.Valid(equipment)) SceneDb.SetAttachTo(equipment.Index,default);
            if (SceneDb.Objects.Valid(attached)) SceneDb.SetAttachTo(attached.Index,default);
            Fixture.Tear();
        }
    }

    private static bool CameraDrawCoverage(ExtenderLog log)
    {
        var w=Fixture.Build();
        try
        {
            var rot=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2);
            DbId wall=Fixture.CameraDrawOnlyWall(w.Scene,new(600,0,1),Quaternion.Identity,1);
            DbId mirrored=Fixture.CameraDrawOnlyWall(w.Scene,new(700,0,1),rot,-1);
            DbId control=Fixture.CameraWall(w.Scene,new(800,0,1),true);
            foreach (var item in new[] { (wall,new Vector3(600,30,1),true),
                (mirrored,new Vector3(730,0,1),true), (control,new Vector3(800,0,1),false) })
            {
                var (obj,centre,miss)=item;
                var r=CX.Services.WorldCollision.CameraDrawReference.Scan(w.Scene,centre-new Vector3(1),centre+new Vector3(1));
                if (r.ScanGaps!=CX.Services.WorldCollision.GeometryGap.None || !r.GridComplete ||
                    r.Triangles.Length!=12 || r.MissingGrid!=(miss?12:0) ||
                    (miss?r.OutsideHitBounds!=12:r.OutsideHitBounds!=0))
                    return Fail(log,$"draw reference {obj}: count={r.Triangles.Length} gaps={r.ScanGaps} missing={r.MissingGrid} bounds={r.OutsideHitBounds}");
                foreach (var t in r.Triangles)
                    if (t.Object!=obj || t.Part!=SceneDb.Parts.IdAt(SceneDb.ObjPartFirst[obj.Index]))
                        return Fail(log,"draw reference provenance");
                if (r.Gaps==CX.Services.WorldCollision.GeometryGap.None)
                    return Fail(log,"scoped scan incorrectly certified full world");
            }
            Vector3 eye=new(600,32,1),delta=new(0,-4,0);
            Span<Vector3> q=stackalloc Vector3[4] { new(599.9f,31.9f,.9f),new(600.1f,31.9f,.9f),
                new(600.1f,31.9f,1.1f),new(599.9f,31.9f,1.1f) };
            if (!CX.Services.WorldCollision.CameraEnvelope.TryCreate(eye,q,out var envelope) ||
                !envelope.TrySweptBounds(delta,out var lo,out var hi))
                return Fail(log,"draw reference invalid envelope");
            var legacy=CX.Services.WorldCollision.CameraWorldGeometry.Sweep(w.Scene,envelope,delta);
            var reference=CX.Services.WorldCollision.CameraDrawReference.Scan(w.Scene,lo,hi);
            bool impact=false;
            foreach(var t in reference.Triangles)
                if (envelope.SweepTriangle(t.Triangle.A,t.Triangle.B,t.Triangle.C,delta,out _) ==
                    CX.Services.WorldCollision.EnvelopeContact.Impact) impact=true;
            if (!legacy.Complete || legacy.Contact!=CX.Services.WorldCollision.EnvelopeContact.Clear ||
                reference.ScanGaps!=CX.Services.WorldCollision.GeometryGap.None || !impact)
                return Fail(log,$"draw-only omission not reproduced: legacy={legacy} impact={impact} gaps={reference.ScanGaps}");
            log.Info("EFP_DRAW_REFERENCE_SELFCHECK_PASS (2 displaced meshes, control, legacy omission)");
            return true;
        }
        finally { Fixture.Tear(); }
    }

    private static bool CameraGeometry(ExtenderLog log)
    {
        var w = Fixture.Build();
        DbId rider = default;
        try
        {
            // Cube nearest face y=9.5, near quad starts y=10.9.
            DbId wall = Fixture.CameraWall(w.Scene, new(299.3f,9f,1f), true);
            DbId fallback = Fixture.CameraWall(w.Scene, new(299.3f,7f,1f), false);
            DbId creature = Fixture.CameraWall(w.Scene, new(299.8f,10f,1f), true, HitTest.ClassCharacter);
            rider = Fixture.CameraWall(w.Scene, new(299.8f,10f,1f), true);
            SceneDb.SetAttachTo(rider.Index, creature);
            _ = Fixture.CameraWall(w.Scene, new(299.8f,10f,1f), true, statics:false);
            Vector3 eye = new(300.1f,11f,1f);
            Span<Vector3> q = stackalloc Vector3[4] {
                new(299.7f,10.9f,.8f),new(300.5f,10.9f,.8f),
                new(300.5f,10.9f,1.2f),new(299.7f,10.9f,1.2f) };
            if (!CX.Services.WorldCollision.CameraEnvelope.TryCreate(eye,q,out var envelope))
                return Fail(log,"camera geometry invalid fixture");
            var delta = new Vector3(0,-5,0);
            var r = CX.Services.WorldCollision.CameraWorldGeometry.Sweep(w.Scene,envelope,delta);
            if (!r.Complete || r.Contact != CX.Services.WorldCollision.EnvelopeContact.Impact ||
                r.Object != wall || MathF.Abs(r.Fraction-.28f)>1e-4f || r.FallbackParts<1)
                return Fail(log,$"camera geometry expected nearest static wall, got {r}");
            var owner = new CX.Services.WorldCollision.MotionOwner(1,1,1);
            var window = CX.Services.WorldCollision.CameraWorldGeometry.Capture(w.Scene,owner,100,
                envelope,eye,new Vector3(1,6,1));
            if (window == null || window.Evaluate(owner,100,eye,eye,eye+delta).Decision !=
                CX.Services.WorldCollision.MotionDecision.Limited)
                return Fail(log,"camera geometry snapshot did not constrain native candidate");
            SceneDb.PartEnabled[SceneDb.ObjPartFirst[wall.Index]] = false;
            r = CX.Services.WorldCollision.CameraWorldGeometry.Sweep(w.Scene,envelope,delta);
            if (!r.Complete || r.Object != fallback || MathF.Abs(r.Fraction-.68f)>1e-4f)
                return Fail(log,$"camera geometry expected fallback draw triangles, got {r}");
            SceneDb.PartEnabled[SceneDb.ObjPartFirst[fallback.Index]] = false;
            r = CX.Services.WorldCollision.CameraWorldGeometry.Sweep(w.Scene,envelope,delta);
            if (!r.Complete || r.Contact != CX.Services.WorldCollision.EnvelopeContact.Clear)
                return Fail(log,$"camera geometry admitted character, attachment or non-static object: {r}");
            Span<int> tiny = stackalloc int[1];
            HitGrid.QueryBox(new(299,6,0),new(301,12,2),tiny,out bool complete);
            if (complete) return Fail(log,"camera geometry candidate truncation not reported");
            log.Info("WCS_CAMERA_WORLD_GEOMETRY_SELFCHECK_PASS");
            return true;
        }
        finally
        {
            if (SceneDb.Objects.Valid(rider)) SceneDb.SetAttachTo(rider.Index, default);
            Fixture.Tear();
        }
    }
#endif

    private static bool Fail(ExtenderLog log, string what)
    { log.Info("HitTest.SelfCheck: FAILED -- " + what); return false; }

    /// <summary>A walkmesh bridge's floor casts, against the engine's BSP rule as the oracle: one walkmesh per
    /// 10 m cell, the last filed (<c>SceneBSPAddPart</c>), tested only inside that cell (<c>HitPartOnBSPNode</c>).
    /// The heights are the fixture's literals; the probes are <c>ComputeZValue</c>'s two shapes.</summary>
    private static bool OneWalkmeshPerCell(ExtenderLog log)
    {
        bool ok = true;
        var world = Fixture.Build();
        var bridge = Fixture.BuildBridge(world.Scene);
        HitQuery Probe(float x, float y, float top, float bottom)
        {
            HitQuery q = HitQuery.Ray(world.Scene, new Vector3(x, y, top), new Vector3(x, y, bottom));
            q.Objects = false;
            q.Ground = false;
            return q;
        }

        if (HitTest.Cast(Probe(75f, 96.78f, 10.67f, 8.67f), out HitResult r))
            ok = Fail(log, $"the hint-window probe landed at z={r.Point.Z:F2} on the ramp the deck replaced in its cell");
        if (!HitTest.Cast(Probe(75f, 96.78f, 90f, -9f), out r) || r.Obj != bridge.Deck || MathF.Abs(r.Point.Z - 11f) > 0.01f)
            ok = Fail(log, $"the top-down probe did not land on the deck at z=11 (hit {r.Kind}, z={r.Point.Z:F2})");
        if (!HitTest.Cast(Probe(65f, 95f, 10.67f, 8.67f), out r) || r.Obj != bridge.Neighbour)
            ok = Fail(log, "the next cell lost its own walkmesh to the deck filed beside it");
        if (HitTest.Cast(Probe(80.5f, 95f, 90f, -9f), out r))
            ok = Fail(log, $"the deck answered at x=80.5, outside the cell it is filed in (z={r.Point.Z:F2})");
        if (!HitTest.Cast(Probe(82f, 115f, 90f, -9f), out r) || r.Obj != bridge.SeamFloor)
            ok = Fail(log, $"a walkmesh pivoted on x=80 took cell (8, 11) from its floor (z={r.Point.Z:F2}); the boundary is the lower cell's");
        if (!HitTest.Cast(Probe(78f, 115f, 90f, -9f), out r) || r.Obj != bridge.Seam)
            ok = Fail(log, $"the walkmesh pivoted on x=80 did not answer in cell (7, 11) (z={r.Point.Z:F2})");
        Fixture.Tear();
        return ok;
    }

    /// <summary>The geometry primitives, against the engine's own semantics: a one-sided triangle, a box face
    /// code with its normal, the inside-the-box -1, and the sphere reject.</summary>
    private static bool Primitives(ExtenderLog log)
    {
        bool ok = true;
        // A triangle in the z=0 plane, wound so its normal is +z: a segment coming down hits it, the same
        // segment coming UP does not. One-sidedness is polyhit's, and it is what keeps a pick off far walls.
        Vector3 a = new(-1, -1, 0), b = new(1, -1, 0), c = new(0, 1, 0);
        Vector3 to = new(0, 0, -1);
        if (!HitTest.PolyHit(a, b, c, new Vector3(0, 0, 1), ref to)) ok = Fail(log, "polyhit missed a front-facing triangle");
        else if (MathF.Abs(to.Z) > 1e-5f) ok = Fail(log, $"polyhit point off the plane ({to.Z})");
        Vector3 up = new(0, 0, 1);
        if (HitTest.PolyHit(a, b, c, new Vector3(0, 0, -1), ref up)) ok = Fail(log, "polyhit hit a BACK face");
        // Outside the triangle but on its plane: the edge test must reject.
        Vector3 miss = new(5, 5, -1);
        if (HitTest.PolyHit(a, b, c, new Vector3(5, 5, 1), ref miss)) ok = Fail(log, "polyhit hit outside the edges");

        // The nearest of two parallel triangles wins, because the segment is shortened at the first.
        Vector3 seg = new(0, 0, -5);
        HitTest.PolyHit(a, b, c, new Vector3(0, 0, 5), ref seg);
        Vector3 far0 = new(a.X, a.Y, -2), far1 = new(b.X, b.Y, -2), far2 = new(c.X, c.Y, -2);
        if (HitTest.PolyHit(far0, far1, far2, new Vector3(0, 0, 5), ref seg))
            ok = Fail(log, "a farther triangle took the hit from the nearer one");

        // BoxIntersect's face code: +x face is code 2 (axis 0, sign +1) with normal +x.
        Vector3 bto = new(0, 0, 0);
        int code = HitTest.BoxFace(new Vector3(5, 0, 0), ref bto, new Vector3(-1), new Vector3(1), out Vector3 n);
        if (code != 2 || n != new Vector3(1, 0, 0)) ok = Fail(log, $"box face code {code} normal {n} (want 2, +x)");
        if (MathF.Abs(bto.X - 1f) > 1e-5f) ok = Fail(log, $"box entry point {bto}");
        // Inside the box is -1 and does not shorten the segment.
        Vector3 ito = new(5, 0, 0);
        if (HitTest.BoxFace(Vector3.Zero, ref ito, new Vector3(-1), new Vector3(1), out _) != -1 || ito.X != 5f)
            ok = Fail(log, "a segment starting inside the box was not -1");
        if (HitTest.BoxHit(new Vector3(5, 5, 5), new Vector3(6, 6, 6), new Vector3(-1), new Vector3(1)))
            ok = Fail(log, "BoxHit accepted a segment that misses the box");
        if (!HitTest.SphereHit(new Vector3(-5, 0, 0), new Vector3(5, 0, 0), Vector3.Zero, 1f))
            ok = Fail(log, "SphereHit missed a segment through the centre");
        if (HitTest.SphereHit(new Vector3(-5, 9, 0), new Vector3(5, 9, 0), Vector3.Zero, 1f))
            ok = Fail(log, "SphereHit accepted a segment 9m away");
        return ok;
    }

    /// <summary>A GUI panel's pick, end to end: an ORTHO camera, three control quads laid out at known pixels,
    /// and a pick at each one's own pixel. Without the ortho arm, <c>MouseDir</c>'s <c>tan(0)</c> collapses
    /// every pixel onto the camera's axis and every pick misses or answers the same control.</summary>
    private static bool GuiPick(ExtenderLog log)
    {
        bool ok = true;
        const float Vw = 1024f, Vh = 768f;
        var w = Fixture.BuildGui(Vw, Vh);

        // The ortho mapping is one hundredth of a pixel per world unit, so a control the fixture placed for
        // pixel (px, py) must be hit by a pick at (px, py) -- and only by that one.
        foreach ((int px, int py, DbId want, string name) in Fixture.GuiTargets)
        {
            if (!DbCamera.PickSegment(w.Cam, px, py, 0f, 0f, Vw, Vh, default, out Vector3 a, out Vector3 b))
            { ok = Fail(log, $"the ortho pick refused the pixel ({px},{py}) inside the panel's rect"); continue; }
            // The segment must look down world -Z and move with the pixel: the perspective arm's bug was
            // precisely that it did neither.
            if (MathF.Abs(a.X - b.X) > 1e-5f || MathF.Abs(a.Y - b.Y) > 1e-5f || b.Z >= a.Z)
            { ok = Fail(log, $"the ortho pick at ({px},{py}) is not a world -Z segment ({a} -> {b})"); continue; }
            var q = HitQuery.Pick(w.Scene, a, b);
            q.SurfaceMask = HitQuery.All;
            if (!HitTest.Cast(q, out HitResult r)) ok = Fail(log, $"the pick at ({px},{py}) missed {name}");
            else if (r.Obj != want) ok = Fail(log, $"the pick at ({px},{py}) answered the wrong control, not {name}");
        }

        ok &= TextRow(log, w, Vw, Vh);

        // Coplanar controls tie on depth, and Scene::HitCheckGob @0x45f860 keeps the LAST member that hits: a
        // portrait joined after the frame it sits on answers a pick on it, and the frame answers around it.
        DbId frame = Fixture.GuiExtra(w.Scene, "Frame", 400, 680, 300, 100);
        DbId portrait = Fixture.GuiExtra(w.Scene, "Portrait", 400, 680, 80, 24);
        DbId PickGui(int px, int py)
        {
            if (!DbCamera.PickSegment(w.Cam, px, py, 0f, 0f, Vw, Vh, default, out Vector3 pa, out Vector3 pb)) return default;
            var gq = HitQuery.Pick(w.Scene, pa, pb);
            gq.SurfaceMask = HitQuery.All;
            return HitTest.Cast(gq, out HitResult gr) ? gr.Obj : default;
        }
        if (PickGui(400, 680) != portrait) ok = Fail(log, "a pick on a control coplanar with its panel frame did not answer the control, the later member");
        if (PickGui(500, 680) != frame) ok = Fail(log, "a pick on a panel frame beside its control did not answer the frame");

        // Two different pixels must give two different segments -- the one-line statement of the bug.
        DbCamera.PickSegment(w.Cam, 100, 100, 0f, 0f, Vw, Vh, default, out Vector3 p0, out _);
        DbCamera.PickSegment(w.Cam, 700, 600, 0f, 0f, Vw, Vh, default, out Vector3 p1, out _);
        if (MathF.Abs(p0.X - p1.X) < 1e-4f || MathF.Abs(p0.Y - p1.Y) < 1e-4f)
            ok = Fail(log, "two different pixels produced the same ortho pick position (the tan(0) collapse)");

        // A pixel outside the camera's rect is the engine's own answer of 0, not a cast.
        if (DbCamera.PickSegment(w.Cam, (int)Vw + 10, 10, 0f, 0f, Vw, Vh, default, out _, out _))
            ok = Fail(log, "a pixel to the right of the panel's rect was not refused");
        if (DbCamera.PickSegment(w.Cam, 10, -5, 0f, 0f, Vw, Vh, default, out _, out _))
            ok = Fail(log, "a pixel above the panel's rect was not refused");

        // ...and a PERSPECTIVE camera still takes the other arm: the segment starts at the near plane and
        // the direction changes with the pixel.
        SceneDb.CamViewAngle[w.Cam.Index] = 60f;
        DbCamera.PickSegment(w.Cam, 100, 100, 0f, 0f, Vw, Vh, default, out Vector3 e0, out Vector3 f0);
        DbCamera.PickSegment(w.Cam, 700, 600, 0f, 0f, Vw, Vh, default, out _, out Vector3 f1);
        if ((f0 - e0).Length() < 1e-3f || (f0 - f1).Length() < 1e-3f)
            ok = Fail(log, "the perspective arm stopped varying with the pixel");

        Fixture.Tear();
        return ok;
    }

    /// <summary>A GUI list ROW: a part-less text gob whose only bound is the quad
    /// <c>StringGob::HitCheck</c> @0x492920 tests. Both halves are the check -- the pick must MISS while the
    /// document has no box (as the engine answers) and must hit once the game sets one, with nothing between
    /// but the document change, because the game sets a row's box only after the row exists.</summary>
    private static bool TextRow(ExtenderLog log, Fixture.GuiWorld w, float vw, float vh)
    {
        bool ok = true;
        const int rx = 400, ry = 560, rw = 80, rh = 24;
        const int ExitCx = 400, ExitCy = 440;   // not-an-offset: the Exit quad's centre in its own frame, in panel pixels
        const float k = 0.01f;   // not-an-offset: the fixture's world units per panel pixel
        DbId row = TextObjects.Create(w.Scene, 1);
        if (row.IsNull) return Fail(log, "the text record for the list-row pick could not be made");
        int ri = row.Index;
        SceneDb.ObjPos[ri] = new Vector3((rx - rw * 0.5f) * k, (ry + rh * 0.5f) * k, 0f);
        SceneDb.ObjRot[ri] = Quaternion.Identity;
        SceneDb.ObjScale[ri] = 1f;
        SceneDb.ObjWorld[ri] = Matrix4x4.CreateTranslation(SceneDb.ObjPos[ri]);
        HitBounds.Refresh(ri);

        DbCamera.PickSegment(w.Cam, rx, ry, 0f, 0f, vw, vh, default, out Vector3 a, out Vector3 b);
        var q = HitQuery.Pick(w.Scene, a, b);
        q.SurfaceMask = HitQuery.All;
        if (HitTest.Cast(q, out HitResult r) && r.Obj == row)
            ok = Fail(log, "a text gob whose document has no box was pickable");

        TextSlots.SetMaxWidth(row, rw * k);
        TextSlots.SetMaxHeight(row, rh * k);
        HitBounds.Refresh(ri);
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "the pick on a list row missed it entirely");
        else if (r.Obj != row) ok = Fail(log, "the pick on a list row answered something else -- the row is not in the index");
        else if (r.Part != -1) ok = Fail(log, "a text gob's hit named a part; it has none");

        // ...and ONLY on its own quad: two rows a row-height apart must not answer for each other, which is
        // exactly what the user saw (a click selecting a different row).
        if (DbCamera.PickSegment(w.Cam, rx, ry - rh * 2, 0f, 0f, vw, vh, default, out a, out b))
        {
            var above = HitQuery.Pick(w.Scene, a, b);
            above.SurfaceMask = HitQuery.All;
            if (HitTest.Cast(above, out HitResult ar) && ar.Obj == row)
                ok = Fail(log, "a text gob answered a pick outside its own quad");
        }

        // A model riding line 0, as a chat line's reply button does: in no scene, so only the line walk reaches it.
        // Exit's quad (centred on pixel 400,440 in its own frame) is carried to (rx + rw/2, ry), half over the row,
        // and lifted 0.1 toward the camera -- where BUT_CHAT_REPLY's Portrait node sits, in front of the text.
        DbId rider = w.Exit;
        HitGrid.Remove(rider.Index);
        SceneDb.ObjScene[rider.Index] = default;
        int rp = SceneDb.ObjPartFirst[rider.Index];
        for (int p = rp; p < rp + SceneDb.ObjPartCount[rider.Index]; p++)
            SceneDb.PartWorld[p] = Matrix4x4.CreateTranslation(0f, 0f, 0.1f);
        TextDoc? doc = TextObjects.Of(row);
        if (doc == null) ok = Fail(log, "the list row has no document to hang a line model on");
        else
        {
            float ax = (rx + rw / 2 - ExitCx) * k - SceneDb.ObjPos[ri].X, ay = (ry - ExitCy) * k - SceneDb.ObjPos[ri].Y;
            doc.PublishedQuads = new QuadList { Attached = [(rider, ax, ay)], AttachedCount = 1 };
            DbId PickAt(int px)
            {
                if (!DbCamera.PickSegment(w.Cam, px, ry, 0f, 0f, vw, vh, default, out Vector3 pa, out Vector3 pb))
                    return default;
                var lq = HitQuery.Pick(w.Scene, pa, pb);
                lq.SurfaceMask = HitQuery.All;
                return HitTest.Cast(lq, out HitResult lr) ? lr.Obj : default;
            }
            if (PickAt(rx + rw / 4) != rider)
                ok = Fail(log, "a pick on the model riding a list row's line did not answer that model");
            if (PickAt(rx - rw / 4) != row)
                ok = Fail(log, "a pick on a row with a line model, off the model, did not answer the row");
            if (PickAt(rx + rw * 3 / 4) == rider)
                ok = Fail(log, "a line model answered a pick outside its row's quad -- the engine never casts there");

            float lx = (rx - rw / 2 - 20 - ExitCx) * k - SceneDb.ObjPos[ri].X;
            doc.PublishedQuads = new QuadList { Attached = [(rider, lx, ay)], AttachedCount = 1 };
            const int portrait = rx - rw / 2 - 30;
            if (PickAt(portrait) == rider)
                ok = Fail(log, "a line model left of a quad with no hit margin answered a pick -- the engine never casts there");
            ((TextDisplayInfo*)doc.InfoBuf)->HitMargin = 0.4f;
            TextSlots.SyncDisplayInfo(row);
            HitBounds.Refresh(ri);
            if (PickAt(portrait) != rider)
                ok = Fail(log, "a pick on a chat line's portrait, left of its text but inside the hit margin the chat "
                             + "window writes through the display block, did not answer the portrait");
            if (PickAt(rx - rw / 2 - 50) == rider)
                ok = Fail(log, "a line model answered a pick past the hit margin -- the quad must be hit first");
            float rxm = (rx + rw / 2 + 20 - ExitCx) * k - SceneDb.ObjPos[ri].X;
            doc.PublishedQuads = new QuadList { Attached = [(rider, rxm, ay)], AttachedCount = 1 };
            if (PickAt(rx + rw / 2 + 30) != rider)
                ok = Fail(log, "a pick right of the text, inside the hit margin, did not answer the line model there "
                             + "-- the margin widens the quad on both sides");
            doc.ResetQuads();
        }

        HitGrid.Remove(ri);
        TextObjects.Destroy(row);
        return ok;
    }

    /// <summary>The spatial index: filing, the segment query, the change-driven re-file (and the same-cell
    /// case that must NOT re-file), and the unfile. It allocates its three objects through the table and
    /// counts only its OWN ids among a query's candidates, because other streams' self-checks run first and
    /// leave records behind.</summary>
    private static bool Grid(ExtenderLog log)
    {
        bool ok = true;
        var got = new int[64];
        var mine = new int[3];
        for (int k = 0; k < 3; k++)
        {
            DbId id = SceneDb.Objects.Alloc();
            if (id.IsNull) return Fail(log, "the object table had no room for the grid check");
            mine[k] = id.Index;
        }
        int a = mine[0], b = mine[1], c = mine[2];


        int[] g = got;
        int Mine(Vector3 from, Vector3 to)
        {
            int n = HitGrid.Query(from, to, g), seen = 0;
            for (int i = 0; i < n; i++)
                if (g[i] == a || g[i] == b || g[i] == c) seen++;
            return seen;
        }

        SceneDb.HitObjBMin[a] = new Vector3(0, 0, 0); SceneDb.HitObjBMax[a] = new Vector3(1, 1, 1);
        SceneDb.HitObjBMin[b] = new Vector3(100, 0, 0); SceneDb.HitObjBMax[b] = new Vector3(101, 1, 1);
        HitGrid.File(a); HitGrid.File(b);
        if (Mine(new Vector3(-5, 0.5f, 0.5f), new Vector3(5, 0.5f, 0.5f)) != 1)
            ok = Fail(log, "the grid query did not return exactly the near object");
        // The segment that reaches both cells must return both; the DDA walks the cells between them.
        if (Mine(new Vector3(-5, 0.5f, 0.5f), new Vector3(200, 0.5f, 0.5f)) != 2)
            ok = Fail(log, "the grid query along the row did not return both objects");

        // Change-driven: a move inside the same cell must not re-file, a move out of it must.
        long moved = HitGrid.Refiles, same = HitGrid.RefilesSkipped;
        SceneDb.HitObjBMin[a] = new Vector3(2, 2, 0); SceneDb.HitObjBMax[a] = new Vector3(3, 3, 1);
        HitGrid.File(a);
        if (HitGrid.RefilesSkipped != same + 1 || HitGrid.Refiles != moved)
            ok = Fail(log, "a same-cell move re-filed the grid");
        SceneDb.HitObjBMin[a] = new Vector3(50, 50, 0); SceneDb.HitObjBMax[a] = new Vector3(51, 51, 1);
        HitGrid.File(a);
        if (HitGrid.Refiles != moved + 1) ok = Fail(log, "a move across cells did not re-file the grid");
        if (Mine(new Vector3(-5, 0.5f, 0.5f), new Vector3(5, 0.5f, 0.5f)) != 0)
            ok = Fail(log, "the grid still answers for the object's old cell");
        if (Mine(new Vector3(50.5f, 45, 0.5f), new Vector3(50.5f, 55, 0.5f)) != 1)
            ok = Fail(log, "the grid does not answer for the object's new cell");

        HitGrid.Remove(a);
        if (Mine(new Vector3(50.5f, 45, 0.5f), new Vector3(50.5f, 55, 0.5f)) != 0)
            ok = Fail(log, "an unfiled object still answers");

        // An object wider than the per-object cell budget goes on the oversize list and is always visited.
        int over = HitGrid.Oversize;
        SceneDb.HitObjBMin[c] = new Vector3(-500, -500, 0); SceneDb.HitObjBMax[c] = new Vector3(500, 500, 1);
        HitGrid.File(c);
        if (HitGrid.Oversize != over + 1) ok = Fail(log, "a wide object was not put on the oversize list");
        if (Mine(new Vector3(9000, 9000, 0), new Vector3(9001, 9001, 1)) != 1)
            ok = Fail(log, "the oversize list was not visited");

        for (int k = 0; k < 3; k++)
        {
            HitGrid.Remove(mine[k]);
            SceneDb.HitObjBMin[mine[k]] = new Vector3(1f); SceneDb.HitObjBMax[mine[k]] = new Vector3(-1f);
            SceneDb.Objects.Free(SceneDb.Objects.IdAt(mine[k]));
        }
        return ok;
    }

    /// <summary>The RECYCLED slot: one dirty entry carrying both a destroy and a create must leave the NEW
    /// tenant in the index. A free and an alloc between two <c>TakeDirty</c> points OR into one entry, and an
    /// area change does exactly that to every tile -- taking the destroy and skipping the rest unfiles the new
    /// area's FLOOR, which never moves again, so nothing ever marks it for a re-file.</summary>
    private static bool Recycle(ExtenderLog log)
    {
        bool ok = true;
        var got = new int[64];
        var world = Fixture.Build();
        var at = new Vector3(400f, 400f, 0f);
        DbId dead = Fixture.Floor(world.Scene, at);
        int slot = dead.Index;

        // The area edge: the old floor dies and a new one takes the SAME slot, with no fold between them.
        SceneDb.Objects.TakeDirty();
        SceneDb.Parts.TakeDirty();
        Fixture.Kill(dead);
        DbId live = Fixture.Floor(world.Scene, at);
        if (live.Index != slot)
        {
            Fixture.Tear();
            return Fail(log, "the object table did not hand the freed slot straight back -- the recycle case "
                           + "cannot be set up (the free list is not LIFO any more)");
        }
        if ((SceneDb.Objects.DirtyAt(slot) & (Dirty.Destroyed | Dirty.Created)) != (Dirty.Destroyed | Dirty.Created))
            ok = Fail(log, "a free plus an alloc did not leave BOTH marks on the slot -- the hazard this case "
                         + "covers no longer exists, and the case is testing nothing");

        // The fold, then the floor probe ComputeZValue issues: a vertical segment straight down.
        long recycled = HitFeed.Recycled;
        HitFeed.Fold();
        if (HitFeed.Recycled != recycled + 1)
            ok = Fail(log, "the fold did not report the slot as a hand-over");
        int n = HitGrid.Query(at + new Vector3(0, 0, 1f), at - new Vector3(0, 0, 1f), got);
        bool filed = false;
        for (int i = 0; i < n; i++) if (got[i] == slot) filed = true;
        if (!filed) ok = Fail(log, "the fold UNFILED the recycled slot's new tenant -- the index does not "
                                 + "hand back a record the database holds");
        var q = HitQuery.Ray(world.Scene, at + new Vector3(0, 0, 1f), at - new Vector3(0, 0, 1f), statics: true);
        q.SurfaceMask = HitQuery.All;
        q.Ground = false;
        if (!HitTest.Cast(q, out HitResult r))
            ok = Fail(log, "a floor probe over the recycled floor found no ground (the Z=9 sentinel case)");
        else if (r.Obj != live)
            ok = Fail(log, $"the floor probe answered record {r.Obj.Value}, not the new tenant {live.Value}");

        Fixture.Tear();
        return ok;
    }

    /// <summary>The RE-MARK: a second mark on a record already on the dirty list, carrying a bit it already
    /// had and driving no compose. Nothing the fold compares could see it -- the bits do not change, the list
    /// does not grow, the compose count stands still -- so the stamp is <see cref="DbTable.MarkClock"/>. If
    /// this check fails, a re-marked record keeps a stale hit box: it is clicked where it WAS.</summary>
    private static bool ReMark(ExtenderLog log)
    {
        bool ok = true;
        var world = Fixture.Build();
        var at = new Vector3(600f, 600f, 0f);
        DbId o = Fixture.Floor(world.Scene, at);
        int i = o.Index;

        // Settled: one fold has seen this record, so its stamp is current.
        SceneDb.Objects.TakeDirty();
        SceneDb.Objects.Mark(i, Dirty.Xform);
        HitFeed.Fold();
        float z0 = SceneDb.HitObjBMax[i].Z;
        long refreshed = HitBounds.Refreshed;
        HitFeed.Fold();
        if (HitBounds.Refreshed != refreshed)
            ok = Fail(log, "a second fold over an unchanged entry refreshed it anyway -- the stamp is not "
                         + "skipping, and the whole still-frame saving is gone");

        // The re-mark: the world matrices move (as a compose would have left them), the SAME dirty bit is
        // re-OR'd, and nothing composes. Neither the bits, the list length nor the compose count moves.
        Dirty bits = SceneDb.Objects.DirtyAt(i);
        int takes = SceneDb.Objects.DirtyTakes, n = SceneDb.Objects.DirtyCount;
        int serial = DbAnim.ComposeCount[i];
        int first = SceneDb.ObjPartFirst[i];
        for (int p = first; p < first + SceneDb.ObjPartCount[i]; p++)
            SceneDb.PartWorld[p] *= Matrix4x4.CreateTranslation(0f, 0f, 10f);
        SceneDb.Objects.Mark(i, Dirty.Xform);
        if (SceneDb.Objects.DirtyAt(i) != bits || SceneDb.Objects.DirtyTakes != takes
            || SceneDb.Objects.DirtyCount != n || DbAnim.ComposeCount[i] != serial)
            ok = Fail(log, "the re-mark moved one of the signals it is supposed to be invisible to -- this "
                         + "case is testing nothing");

        HitFeed.Fold();
        if (MathF.Abs(SceneDb.HitObjBMax[i].Z - z0 - 10f) > 1e-3f)
            ok = Fail(log, $"the fold did not refresh a RE-MARKED record: its hit box tops out at "
                         + $"{SceneDb.HitObjBMax[i].Z} and the geometry at {z0 + 10f}");

        Fixture.Tear();
        return ok;
    }

    /// <summary>A floor cast onto a tile merge bucket's head lands on the mesh the part DRAWS. Oracle: the
    /// hand-written 0.01, the drawn height of <c>tin01_a07_02</c>'s rug read off the model file.</summary>
    private static bool MergedHead(ExtenderLog log)
    {
        bool ok = true;
        var world = Fixture.Build();
        var at = new Vector3(700f, 700f, 0f);
        Fixture.MergedHead(world.Scene, at);
        HitQuery q = HitQuery.Ray(world.Scene, at + new Vector3(0.5f, 0.5f, 0.5f), at + new Vector3(0.5f, 0.5f, -0.5f), statics: true);
        if (!HitTest.Cast(q, out HitResult r))
            ok = Fail(log, "a floor cast straight down onto a merged tile bucket hit nothing");
        else if (MathF.Abs(r.Point.Z - 0.01f) > 1e-3f)
            ok = Fail(log, $"a floor cast onto a merged tile bucket landed at z {r.Point.Z:F3}, the drawn rug is at "
                         + "0.010 -- the hit test is casting the node's own mesh under the bucket's zeroed pose");
        Fixture.Tear();
        return ok;
    }

    /// <summary>A foot's floor cast (<see cref="HitQuery.PassWater"/>) through a surface drawn as water lands on the
    /// bed under it, and still stands on a plain deck; a cast without it stands on both. Oracle: the fixture's
    /// literal heights, bed z 0 and surfaces z 1.</summary>
    private static bool ThroughWater(ExtenderLog log)
    {
        bool ok = true;
        var world = Fixture.Build();
        var at = new Vector3(740f, 700f, 0f);
        Vector3 water = at + new Vector3(-3.4f, 0f, 0f), deck = at + new Vector3(3.4f, 0f, 0f);
        int recipes = DrawRecipe.Count, inUse = DrawRecipe.RetiredInUse;
        Fixture.Pool pool = Fixture.BuildPool(world.Scene, at);
        if (!HitTest.IsWater(pool.WaterPart) || !HitTest.IsWater(pool.StockPart) || !HitTest.IsWater(pool.PondPart)
            || HitTest.IsWater(pool.DeckPart))
            ok = Fail(log, "the hinted water, the stock water and the placeable's pond did not all read as water, or the deck did");
        ok &= LandsAt(log, world.Scene, water, false, 1f, "a plain cast onto water");
        ok &= LandsAt(log, world.Scene, water, true, 0f, "a foot cast onto water");
        ok &= LandsAt(log, world.Scene, at, true, 0f, "a foot cast onto stock water with shiny water off");
        ok &= LandsAt(log, world.Scene, deck, true, 1f, "a foot cast onto a plain deck");
        ok &= LandsAt(log, world.Scene, at + new Vector3(0f, -3.4f, 0f), false, 1f, "a plain cast onto a placeable's pond");
        ok &= LandsAt(log, world.Scene, at + new Vector3(0f, -3.4f, 0f), true, 0f, "a foot cast onto a placeable's pond");
        ok &= FootCastThroughWater(log, world.Scene, water);
        Fixture.Tear();
        if (DrawRecipe.Count != recipes || DrawRecipe.RetiredInUse != inUse)
            ok = Fail(log, "the pool's recipes outlived the fixture's teardown, or were retired while its parts still drew them");
        return ok;
    }

    /// <summary>The foot's own cast, <see cref="SceneRay.DbCast"/> on a minted scene facade, reaches the bed under
    /// the water. The vtable block is built here only when nothing has built it yet, which is run-demo.</summary>
    private static bool FootCastThroughWater(ExtenderLog log, DbId scene, Vector3 xy)
    {
        bool fresh = !Seam.Facade.Built;
        if (fresh && Seam.Facade.Build(new Seam.SeamRegistry(), log, census: false) < 0)
            return Fail(log, "the seam's vtable block could not be built, so the foot's own cast cannot be checked");
        nint shell = Seam.Facade.Mint(Seam.FacadeKind.Scene, scene);
        bool ok = shell != 0 || Fail(log, "the pool's scene took no facade");
        if (shell != 0)
        {
            Seam.SeamShell.NoteScene(shell, world: true);
            if (!SceneRay.DbCast(shell, xy + new Vector3(0f, 0f, 3f), xy + new Vector3(0f, 0f, -1f), IntPtr.Zero,
                                 out Vector3 hit, out _, statics: true))
                ok = Fail(log, "the foot's own cast onto water hit nothing");
            else if (MathF.Abs(hit.Z) > 1e-3f) ok = Fail(log, $"the foot's own cast onto water landed at z {hit.Z:F3}, want 0.000");
            Seam.Facade.Retire(shell);
        }
        if (fresh) Seam.Facade.DropTables();
        return ok;
    }

    private static bool LandsAt(ExtenderLog log, DbId scene, Vector3 xy, bool passWater, float want, string what)
    {
        HitQuery q = HitQuery.Ray(scene, xy + new Vector3(0f, 0f, 3f), xy + new Vector3(0f, 0f, -1f), statics: true);
        q.PassWater = passWater;
        if (!HitTest.Cast(q, out HitResult r)) return Fail(log, $"{what} hit nothing");
        if (MathF.Abs(r.Point.Z - want) > 1e-3f) return Fail(log, $"{what} landed at z {r.Point.Z:F3}, want {want:F3}");
        return true;
    }

    /// <summary>Build a synthetic scene in the real tables and cast at it: nearest-hit ordering across
    /// objects, the door-alpha gate, a static placeable, a trigger prism, a rotated and scaled object, and
    /// the CHitInfo fill.</summary>
    private static bool Scene(ExtenderLog log)
    {
        bool ok = true;
        var world = Fixture.Build();

        // Ordering: three boxes on the x axis, the cast from -x must take the nearest.
        var q = HitQuery.Pick(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(50, 0, 0.5f));
        if (!HitTest.Cast(q, out HitResult r)) ok = Fail(log, "the pick missed every box");
        else if (r.Obj != world.Near) ok = Fail(log, "the pick took a farther box than the nearest");
        else if (r.Kind != HitKind.Object) ok = Fail(log, $"the pick reported kind {r.Kind}, want Object");
        else if (r.Point.X > -9f) ok = Fail(log, $"the hit point {r.Point} is not on the near box's -x face");

        // ...and from +x it must take the other end, which is the same test run backwards.
        q.From = new Vector3(20, 0, 0.5f); q.To = new Vector3(-50, 0, 0.5f);
        if (!HitTest.Cast(q, out r) || r.Obj != world.Far) ok = Fail(log, "the reversed pick did not take the far box");

        // The door gate: a door faded to or below mindooralpha is not pickable, above it is. Each record
        // below owns its own x column, so the cast along y can only be answered by the one it aims at.
        q = HitQuery.Pick(world.Scene, new Vector3(30, -50, 0.5f), new Vector3(30, 50, 0.5f));
        SceneDb.HitObjFadeAlpha[world.Door.Index] = HitTest.MinDoorAlpha;
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a faded-out door was still hit");
        SceneDb.HitObjFadeAlpha[world.Door.Index] = 1f;
        if (!HitTest.Cast(q, out r) || r.Obj != world.Door) ok = Fail(log, "an opaque door was not hit");
        // DB mode has no Gob+0x10c: DoorFade.StepDb is the ONE writer of the fade, and it must leave the
        // pick's column and the draw's PartFade agreeing -- a door faded out of the picture but not out of
        // the pick (or the reverse) is the bug that single writer exists to prevent.
        SceneDb.HitObjFadeAlpha[world.Door.Index] = 1f;
        for (int i = 0; i < 40; i++) DoorFade.StepDb(world.Door, 0.1f, false, HitTest.MinDoorAlpha);
        int dp = SceneDb.ObjPartFirst[world.Door.Index];
        if (SceneDb.HitObjFadeAlpha[world.Door.Index] != HitTest.MinDoorAlpha)
            ok = Fail(log, $"StepDb did not clamp the fade to mindooralpha ({SceneDb.HitObjFadeAlpha[world.Door.Index]})");
        if (SceneDb.PartFade[dp] != SceneDb.HitObjFadeAlpha[world.Door.Index])
            ok = Fail(log, "StepDb left PartFade and the pick's fade column disagreeing");
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a door faded out by StepDb was still hit");
        for (int i = 0; i < 40; i++) DoorFade.StepDb(world.Door, 0.1f, true, HitTest.MinDoorAlpha);
        if (SceneDb.HitObjFadeAlpha[world.Door.Index] != 1f || SceneDb.PartFade[dp] != 1f)
            ok = Fail(log, "StepDb did not drive the fade back to opaque in both columns");
        if (!HitTest.Cast(q, out r) || r.Obj != world.Door) ok = Fail(log, "a door StepDb reopened was not hit");

        // ...and an object at zero alpha is out of the pick entirely (Scene::HitCheckGob's own gate).
        SceneDb.HitObjAlpha[world.Door.Index] = 0f;
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a zero-alpha object was still hit");
        SceneDb.HitObjAlpha[world.Door.Index] = 1f;

        // A character is hit unless the caller said to skip characters.
        q = HitQuery.Pick(world.Scene, new Vector3(50, -50, 0.5f), new Vector3(50, 50, 0.5f));
        if (!HitTest.Cast(q, out r) || r.Obj != world.Creature) ok = Fail(log, "a creature was not hit");
        q.SkipCharacters = true;
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a creature was hit with SkipCharacters set");

        // An effect-classified model is never hit, whatever its alpha.
        q = HitQuery.Pick(world.Scene, new Vector3(110, -50, 0.5f), new Vector3(110, 50, 0.5f));
        if (HitTest.Cast(q, out r)) ok = Fail(log, "an effect model was hit");

        // The static placeable: reachable with StaticPlaceables, invisible without -- and WITHOUT the engine's
        // global, which is the whole point of making it a per-cast flag.
        q = HitQuery.Pick(world.Scene, new Vector3(70, -50, 0.5f), new Vector3(70, 50, 0.5f));
        q.StaticPlaceables = false;
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a static placeable was hit by a cast that did not ask for them");
        q.StaticPlaceables = true;
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "a static placeable was not hit by a statics cast");
        else if (r.Obj != world.StaticProp) ok = Fail(log, "the statics cast hit the wrong record");
        else if (r.Kind != HitKind.Static) ok = Fail(log, $"a static hit reported kind {r.Kind}, want Static");

        // The trigger prism: only a cast whose surface mask carries the trigger bit sees it.
        q = HitQuery.Ray(world.Scene, new Vector3(90, -50, 0.5f), new Vector3(90, 50, 0.5f));
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a trigger was hit by a cast whose mask clears bit 30");
        q.SurfaceMask = HitQuery.All;
        if (!HitTest.Cast(q, out r) || r.Obj != world.Trigger) ok = Fail(log, "a trigger was not hit with the trigger bit set");
        else
        {
            if (r.Surface != HitQuery.TriggerSurface) ok = Fail(log, $"the trigger hit reported surface {r.Surface}");
            if (r.Trigger != Fixture.TriggerPayload) ok = Fail(log, $"the trigger payload came back as 0x{r.Trigger:x}");
        }

        // A rotated + scaled object: the segment must enter its ROTATED face, so the world hit point and the
        // world normal are both answers only a correct per-part inverse can give. A 1m box scaled 3x and spun
        // 30 degrees about z, cast along x through its centre line: the entry is on the local -x face at
        // x = -1.5/cos(30) from the centre, and the normal is that face's, rotated.
        q = HitQuery.Pick(world.Scene, new Vector3(120, 0, 0.5f), new Vector3(180, 0, 0.5f));
        if (!HitTest.Cast(q, out r) || r.Obj != world.Spun) ok = Fail(log, "a rotated, scaled object was not hit");
        else
        {
            float want = 130f - 1.5f / MathF.Cos(MathF.PI / 6f);
            if (MathF.Abs(r.Point.X - want) > 0.01f) ok = Fail(log, $"the rotated hit landed at x={r.Point.X:F4}, want {want:F4}");
            if (MathF.Abs(r.Normal.Length() - 1f) > 1e-3f) ok = Fail(log, $"the rotated hit's normal is not unit ({r.Normal})");
            Vector3 wn = new(-MathF.Cos(MathF.PI / 6f), -MathF.Sin(MathF.PI / 6f), 0f);
            if ((r.Normal - wn).Length() > 0.01f) ok = Fail(log, $"the rotated hit's normal is {r.Normal}, want {wn}");
        }

        // Triangle mode on the near box: a face index, and NO normal -- the engine's PartTriMesh triangle arm
        // leaves CHitInfo+0x5c zero, which a caller must be able to tell apart from a real normal.
        q = HitQuery.Ray(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(-5, 0, 0.5f));
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "triangle mode missed the near box");
        else
        {
            if (r.Obj != world.Near) ok = Fail(log, "triangle mode hit the wrong box");
            // PartTriMesh's triangle arm ClearOutputs and writes only the two points: ClearOutput's -1 face,
            // no surface bit and no normal are what the game reads back, so they are what CX must report.
            if (r.Face != -1) ok = Fail(log, $"a PartTriMesh triangle hit reported face {r.Face} (vanilla leaves -1)");
            if (r.Surface != -1) ok = Fail(log, $"a PartTriMesh triangle hit reported surface {r.Surface} (vanilla writes none)");
            if (r.Normal != Vector3.Zero) ok = Fail(log, "a PartTriMesh triangle hit returned a normal (vanilla leaves it zero)");
            if (r.LocalPoint == Vector3.Zero) ok = Fail(log, "a triangle hit left the part-space point at zero");
            if (MathF.Abs(r.Point.X + 10.5f) > 1e-3f) ok = Fail(log, $"the triangle hit point is {r.Point}, want x=-10.5");
        }

        // The ignore list, as Scene::HitCheckGob applies it: the nearest box skipped, the next one taken.
        q = HitQuery.Pick(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(50, 0, 0.5f));
        q.Ignore = new[] { world.Near }; q.IgnoreCount = 1;
        if (!HitTest.Cast(q, out r) || r.Obj != world.Mid) ok = Fail(log, "an ignored object was still hit");
        // The seam's form of the same list: a bitset over record indices, with no length ceiling (a mouse pick's
        // list holds every non-usable object in the area).
        q = HitQuery.Pick(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(50, 0, 0.5f));
        q.IgnoreBits = new ulong[(SceneDb.MaxObjects + 63) / 64];
        q.IgnoreBits[world.Near.Index >> 6] |= 1UL << (world.Near.Index & 63);
        if (!HitTest.Cast(q, out r) || r.Obj != world.Mid) ok = Fail(log, "an object on the ignore bitset was still hit");
        // An area transition (AurPartTriggerCreate's prism, DbTriggers in DB mode): the trigger bit admits it and the
        // hit carries its payload; without the bit the segment passes through.
        DbTriggers.AddForCheck(new[] { new Vector3(300, -1, 0.5f), new Vector3(302, -1, 0.5f), new Vector3(302, 1, 0.5f),
                                       new Vector3(300, -1, 0.5f), new Vector3(302, 1, 0.5f), new Vector3(300, 1, 0.5f) },
                               world.Scene, 0x7777);
        q = HitQuery.Ray(world.Scene, new Vector3(301, 0, 10f), new Vector3(301, 0, -10f));
        q.SurfaceMask = HitQuery.All;
        if (!HitTest.Cast(q, out r) || r.Trigger != 0x7777 || r.Surface != HitQuery.TriggerSurface || MathF.Abs(r.Point.Z - 0.5f) > 1e-3f)
            ok = Fail(log, "an area-transition prism was not hit with its payload");
        q.SurfaceMask = HitQuery.NoTriggers;
        if (HitTest.Cast(q, out r) && r.Trigger == 0x7777) ok = Fail(log, "a cast without the trigger bit hit a transition");
        // The scene's destruction takes its prisms and only its prisms: the highlight would read a freed one.
        DbTriggers.AddForCheck(new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) }, default, 0x8888);
        DbTriggers.SceneRevoke(world.Scene);
        if (DbTriggers.Count != 1) ok = Fail(log, $"a scene revoke left {DbTriggers.Count} prism(s), want 1 (the other scene's)");
        q.SurfaceMask = HitQuery.All;
        if (HitTest.Cast(q, out r) && r.Trigger == 0x7777) ok = Fail(log, "a revoked scene's transition was still hit");
        // The highlight reads the prism's copies only: the self-check entry's engine pointer is garbage, so an
        // enrolment that dereferenced it would fault here instead of counting.
        DbTriggers.Entry lit = DbTriggers.At(0);
        lit.Outline = new[] { new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(2, 2, 0) };
        lit.Highlighted = true; lit.Half = true; lit.Height = 1f; lit.Colour = new Vector4(1f, 1f, 1f, 0.5f);
        long enrolled = TriggerHighlight.Enrolled;
        TriggerHighlight.Enroll();
        if (TriggerHighlight.Enrolled != enrolled + 1) ok = Fail(log, "a lit prism was not enrolled from its copied state");
        lit.Colour.W = 0f;
        TriggerHighlight.Enroll();
        if (TriggerHighlight.Enrolled != enrolled + 1) ok = Fail(log, "a prism with alpha 0 was enrolled");
        DbTriggers.ClearForCheck();
        TriggerHighlight.Enroll();

        // A grafted body piece reports its creature: the game reads the hit object's external type off it.
        DbId nearUp = SceneDb.ObjAttachTo[world.Near.Index];
        SceneDb.ObjAttachTo[world.Near.Index] = world.Mid;
        SceneDb.ObjSeamFlags[world.Near.Index] |= (uint)SeamFlag.Composed;
        q = HitQuery.Pick(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(50, 0, 0.5f));
        if (!HitTest.Cast(q, out r) || r.Obj != world.Mid || MathF.Abs(r.Point.X + 10.5f) > 0.6f)
            ok = Fail(log, "a hit on a grafted piece did not report its creature at the piece's own point");
        SceneDb.ObjSeamFlags[world.Near.Index] &= ~(uint)SeamFlag.Composed;
        SceneDb.ObjAttachTo[world.Near.Index] = nearUp;

        // A miss leaves the record cleared, kind None -- never a stale hit from the cast before.
        q = HitQuery.Pick(world.Scene, new Vector3(-50, 500, 0.5f), new Vector3(50, 500, 0.5f));
        if (HitTest.Cast(q, out r) || r.Kind != HitKind.None || r.Face != -1)
            ok = Fail(log, "a miss did not come back cleared");

        // A scaled trigger: the engine's PartTrigger::HitCheckGeom never applies the accumulated scale, so a
        // prism on an object scaled 4x still covers only its own 2m extent. A cast aimed 3m off-centre must
        // miss it, and one aimed through the centre must hit.
        q = HitQuery.Ray(world.Scene, new Vector3(200, -50, 0.5f), new Vector3(200, 50, 0.5f));
        q.SurfaceMask = HitQuery.All;
        if (!HitTest.Cast(q, out r) || r.Obj != world.BigTrigger) ok = Fail(log, "a scaled trigger was not hit at all");
        q.From = new Vector3(203, -50, 0.5f); q.To = new Vector3(203, 50, 0.5f);
        if (HitTest.Cast(q, out r)) ok = Fail(log, "a scaled trigger grew with its object's scale (vanilla ignores it)");

        // g_HitCheckBoxExpansion widens a box pick, and the engine adds it AFTER scaling the box by the
        // accumulated scale -- so on the 3x object the box grows by the expansion itself, not by 3x it. The
        // 30-degree spin turns a 0,5 face offset into 0,5/cos(30) along the ray; applying the expansion
        // before the scale instead would move the hit by three times that, which is the discriminator.
        q = HitQuery.Pick(world.Scene, new Vector3(120, 0, 0.5f), new Vector3(180, 0, 0.5f));
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "the expansion check's unexpanded pick missed");
        float bare = r.Point.X;
        q.BoxExpand = new Vector3(0.5f);
        float wantMove = 0.5f / MathF.Cos(MathF.PI / 6f);
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "an expanded box pick missed");
        else if (MathF.Abs((bare - r.Point.X) - wantMove) > 0.02f)
            ok = Fail(log, $"the box expansion moved the hit by {bare - r.Point.X:F3}m, want {wantMove:F3} "
                         + "(it must be added after the scale, not before)");
        q.BoxExpand = default;

        // A mouse pick reaches the cast through the seam, which must carry the engine's margin onto a box pick:
        // without it a small or sunk object loses the click area the stock client gives it.
        byte* rec = stackalloc byte[EngineLayout.SizeOfHitInfo];
        for (int i = 0; i < EngineLayout.SizeOfHitInfo; i++) rec[i] = 0;
        var hi = new CHitInfo((nint)rec);
        hi.SafeIndex = -1;
        hi.BoxOnly = 1;
        var seam = CX.Alloy.Seam.SeamHit.Query(world.Scene, new Vector3(120, 0, 0.5f), new Vector3(180, 0, 0.5f),
                                               (nint)rec, new ulong[(SceneDb.MaxObjects + 63) / 64], new Vector3(0.5f));
        if (!HitTest.Cast(seam, out r)) ok = Fail(log, "a box pick through the seam missed");
        else if (MathF.Abs((bare - r.Point.X) - wantMove) > 0.02f)
            ok = Fail(log, $"a box pick through the seam moved the hit by {bare - r.Point.X:F3}m, want {wantMove:F3} "
                         + "(the engine's g_HitCheckBoxExpansion margin)");

        // The margin reaches a ray that passes just OUTSIDE the exact box -- which is the whole point of it -- so
        // the object's sphere and box rejects must not drop that ray before the widened part box is tested.
        // The spun 3x cube's world box tops out at z 2.0; a pick at z 2.2 misses it bare and hits it widened.
        q = HitQuery.Pick(world.Scene, new Vector3(120, 0, 2.2f), new Vector3(180, 0, 2.2f));
        if (HitTest.Cast(q, out r) && r.Obj == world.Spun) ok = Fail(log, "a bare box pick hit 0.2m above the box");
        q.BoxExpand = new Vector3(0.5f);
        if (!HitTest.Cast(q, out r) || r.Obj != world.Spun)
            ok = Fail(log, "a box pick 0.2m above the box missed with a 0.5m margin (an object reject ran unwidened)");
        q.BoxExpand = default;

        // The walkmesh part: box-only must NOT apply to it. The engine's PartAABB::HitCheckGeom does not read
        // CHitInfo+0x20, and if CX let it, a pick whose camera stands inside the tile's walkmesh box would
        // collapse onto the camera and click-to-move would stop working -- so the box pick must land on the
        // walkmesh SURFACE, metres away, not at the ray origin.
        q = HitQuery.Pick(world.Scene, new Vector3(150, 0, 20f), new Vector3(150, 0, -20f));
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "a box-only pick did not reach the walkmesh");
        else
        {
            if (r.Obj != world.Floor) ok = Fail(log, "the walkmesh pick hit the wrong record");
            if (r.Kind != HitKind.Static) ok = Fail(log, $"the walkmesh pick reported kind {r.Kind}");
            if (MathF.Abs(r.Point.Z) > 0.01f) ok = Fail(log, $"the walkmesh pick landed at z={r.Point.Z:F3}, want the surface at 0");
            if (r.Face < 0) ok = Fail(log, "a walkmesh hit came back with no face index (the AABB arm writes one)");
            if (r.Surface < 0) ok = Fail(log, "a walkmesh hit came back with no surface id");
            if (r.Normal == Vector3.Zero) ok = Fail(log, "a walkmesh hit came back with no normal (the AABB arm writes one)");
        }
        // ...and the walkmesh is gated by hitcheck_static_bsp_parts, not by the placeable flag.
        q.WalkMesh = false;
        if (HitTest.Cast(q, out r)) ok = Fail(log, "the walkmesh was hit with its own gate off");
        q.WalkMesh = true;
        // The surface mask DOES filter a walkmesh face (HitCheckAABBnode is the one arm that tests it).
        // Ground off explicitly: the z=0 plane arm answers any downward segment that crosses zero, so it
        // would mask whether the WALKMESH's own surface filter worked. (It is also what the ambient default
        // used to hide here.)
        q.SurfaceMask = 0;
        q.Ground = false;
        if (HitTest.Cast(q, out r))
            ok = Fail(log, $"a walkmesh face was hit with its surface masked out (part {r.Part}, "
                         + $"face {r.Face}, surface {r.Surface})");

        // ...and the z=0 ground plane, which is the last static arm: with it ON the same masked cast still
        // answers the plane, with Obj null and no face -- vanilla's own shape for that hit.
        q.Ground = true;
        if (!HitTest.Cast(q, out r)) ok = Fail(log, "the z=0 ground plane did not answer a downward segment");
        else if (!r.Obj.IsNull || r.Part != -1 || r.Face != -1 || MathF.Abs(r.Point.Z) > 1e-4f)
            ok = Fail(log, $"the ground-plane hit is not vanilla's shape (obj {r.Obj.Value}, part {r.Part}, at {r.Point})");
        q.Ground = false;

        // A disabled part prunes its subtree: the engine reaches a child only through its parent.
        q = HitQuery.Pick(world.Scene, new Vector3(-50, 0, 0.5f), new Vector3(50, 0, 0.5f));
        int np = SceneDb.ObjPartFirst[world.Near.Index];
        SceneDb.PartEnabled[np] = false;
        if (HitTest.Cast(q, out r) && r.Obj == world.Near) ok = Fail(log, "a disabled part was still hit");
        SceneDb.PartEnabled[np] = true;

        ok &= FillCheck(log, world);
        Fixture.Tear();
        return ok;
    }

    /// <summary>The CHitInfo fill: every output field at the engine's offset, with the engine's own
    /// conventions (the surface as a bit, the face and SafePointer index at -1 when absent, the local point
    /// left in part space).</summary>
    private static bool FillCheck(ExtenderLog log, Fixture.World world)
    {
        const byte Pattern = 0xCD;                                  // not-an-offset: the fill byte
        const int Pattern32 = unchecked((int)0xCDCDCDCD);           // not-an-offset: the fill byte, widened
        const long Pattern64 = unchecked((long)0xCDCDCDCDCDCDCDCD); // not-an-offset: the fill byte, widened

        bool ok = true;
        var q = HitQuery.Ray(world.Scene, new Vector3(70, -50, 0.5f), new Vector3(70, 50, 0.5f), statics: true);
        q.SurfaceMask = HitQuery.All;
        if (!HitTest.Cast(q, out HitResult r)) return Fail(log, "the fill check's cast missed");

        byte* info = stackalloc byte[EngineLayout.SizeOfHitInfo];
        for (int i = 0; i < EngineLayout.SizeOfHitInfo; i++) info[i] = Pattern;
        // The SafePointer pair is the ONE part of the record a fill is allowed to assume is initialised: the
        // engine's operator= reads the old pointer and unregisters it, so a record that has never been Reset
        // hands it garbage to dereference. Every real caller's record has been through Reset; this one has
        // to be, or the check itself is the crash. (LIVE-FOUND: the 0xCD fill below used to reach
        // SafePointer<CAurObject>::operator= and segfault the client during service start.)
        var h = new CHitInfo((nint)info);
        h.Gob = 0;
        h.SafeIndex = -1;
        HitTest.Fill(r, info);

        if (h.Kind != (int)r.Kind) ok = Fail(log, "CHitInfo kind");
        if (h.Point != r.Point) ok = Fail(log, "CHitInfo point");
        if (h.LocalPoint != r.LocalPoint) ok = Fail(log, "CHitInfo local point");
        if (h.Normal != r.Normal) ok = Fail(log, "CHitInfo normal");
        if (h.Face != r.Face) ok = Fail(log, "CHitInfo face");
        long surf = h.Surface;
        long wantSurf = r.Surface >= 0 ? 1L << r.Surface : 0L;
        if (surf != wantSurf) ok = Fail(log, $"CHitInfo surface 0x{surf:x}, want 0x{wantSurf:x}");
        // The object pointer goes in through the engine's SafePointer::operator= and NEVER by hand: the pair
        // (pointer, back-index) is what ClearOutput and ~CHitInfo walk, and an index of -1 beside a non-null
        // pointer indexes array[-1]. Off-device the symbol does not resolve, so the contract to check is that
        // the pair was left exactly as the caller had it and the refusal was counted.
        long unassigned = HitTest.UnassignedObjects;
        if (EngineFn.SafePointerObjectAssign == null)
        {
            if (unassigned == 0) ok = Fail(log, "an unresolvable SafePointer assignment was not counted");
            // Left exactly as the caller had it: null pointer, -1 index. Never a non-null pointer beside a
            // -1 index, which is the pair ClearOutput and ~CHitInfo index array[-1] with.
            if (h.Gob != 0 || h.SafeIndex != -1)
                ok = Fail(log, "an unresolvable assignment still wrote the SafePointer pair");
        }
        else if (h.Gob != 0)
            // A STATIC hit (this cast's) leaves the object null, exactly as Scene::HitCheck does -- and the
            // engine's own operator= is what put it there, so the back-index is its, not ours.
            ok = Fail(log, "a static hit reported an object in CHitInfo+0x48");
        if (h.Trigger != r.Trigger) ok = Fail(log, "CHitInfo trigger payload");
        // The input fields are the caller's: a fill must not touch them (the engine's does not), so each one
        // still reads back as the whole-record fill pattern.
        if (h.Mode != Pattern32 || h.BoxOnly != Pattern32 || h.RejectInside != Pattern32
            || h.IgnoreCount != Pattern32 || h.SurfaceMask != Pattern64 || h.IgnoreList != Pattern64
            || h.DoorAlpha != Pattern || h.SkipCharacters != Pattern)
            ok = Fail(log, "the fill overwrote an INPUT field of CHitInfo");
        // The offsets themselves: identical on both builds, and the record is 0x80 bytes.
        if (EngineLayout.HitInfoSurfaceMask != 0x08 || EngineLayout.HitInfoBoxOnly != 0x20
            || EngineLayout.HitInfoLocalPoint != 0x34 || EngineLayout.HitInfoSurface != 0x40
            || EngineLayout.HitInfoSafeIndex != 0x50 || EngineLayout.HitInfoFace != 0x58
            || EngineLayout.HitInfoNormal != 0x5c || EngineLayout.HitInfoPartName != 0x68
            || EngineLayout.HitInfoTrigger != 0x70 || EngineLayout.HitInfoRejectInside != 0x78
            || EngineLayout.HitInfoSkipCharacters != 0x7c || EngineLayout.HitInfoDoorAlpha != 0x7d)
            ok = Fail(log, "a CHitInfo offset row does not match the disassembly");
        return ok;
    }

    /// <summary>The micro-benchmark the ticket asks for: N rays against a synthetic area of a few thousand
    /// objects, with the grid's work and the brute-force cost of the same answer beside it. Reported, not
    /// asserted -- a number on a developer's box is a shape, not a budget.</summary>
    internal static bool Bench(ExtenderLog log)
    {
        if (!Empty(log, "Bench")) return false;
        var world = Fixture.BuildGrid(BenchObjects);

        // Triangle mode, so the per-mesh BVH is on the clock too: box-only (what a mouse pick actually uses)
        // is strictly cheaper, and the number that has to beat the engine is the expensive one.
        var q = HitQuery.Ray(world.Scene, Vector3.Zero, Vector3.One);
        q.SurfaceMask = HitQuery.All;
        long t0 = Stopwatch.GetTimestamp();
        int hits = 0;
        for (int i = 0; i < BenchRays; i++)
        {
            float a = i * 0.0163f;
            q.From = new Vector3(MathF.Cos(a) * 400f + 250f, MathF.Sin(a) * 400f + 250f, 0.5f);
            q.To = new Vector3(250f, 250f, 0.5f);
            if (HitTest.Cast(q, out _)) hits++;
        }
        double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
        BenchUsPerPick = ms * 1000.0 / BenchRays;
        long cells = HitTest.CellVisits, objs = HitTest.ObjTests, parts = HitTest.PartTests;

        log.Info($"HitTest.Bench: {BenchRays} picks over {BenchObjects} objects in {ms:F2}ms "
               + $"({ms * 1000.0 / BenchRays:F1}us/pick, {hits} hits); per pick {cells / (double)BenchRays:F1} candidates, "
               + $"{objs / (double)BenchRays:F1} objects tested, {parts / (double)BenchRays:F1} parts; "
               + HitGrid.Stats() + $"; {MeshBvh.Built} mesh trees / {MeshBvh.BuiltFaces} faces");
        Fixture.Tear();
        // The index must actually narrow: a pick that tests every object is a grid that is not working.
        if (objs / (double)BenchRays > BenchObjects / 4.0)
            return Fail(log, $"a pick tested {objs / (double)BenchRays:F0} of {BenchObjects} objects -- the index did not narrow");
        return true;
    }
}
