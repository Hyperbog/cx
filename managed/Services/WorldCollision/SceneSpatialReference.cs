#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Db;

namespace CX.Services.WorldCollision;

internal readonly record struct SceneMutationStamp(long Objects,long Parts,long Scenes,long Tiles,
    int Recipes,long Frame)
{
    internal static SceneMutationStamp Read()=>new(SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,
        SceneDb.Scenes.MarkClock,SceneDb.Tiles.MarkClock,DrawRecipe.ContentSerial,RenderSnapshot.FrameSeq);
}

// Cold owner-thread adapter. Automatically retires marked stale geometry at
// query time, even if the renderer drained its dirty lists. Refresh discovers
// complete observed shard replacements by value, not a guessed dirty set.
// Native writes outside the DB and unmarked changes between refresh/query
// remain unverified. No store escapes this owner and no result is a permit.
internal sealed class SceneSpatialReference
{
    private readonly int _thread=Environment.CurrentManagedThreadId;
    private readonly DbId _scene;
    private readonly ulong _session;
    private readonly Vector3 _lo,_hi;
    private readonly CameraSpatialStore _store;
    private SceneMutationStamp _stamp;
    private SpatialTriangle[][]? _observed;
    private ulong _revision;
    internal int LastRebuilt=>OnThread?_store.LastRebuilt:0;
    private PhysicalSurfaceSummary _physical=PhysicalSurfaceSummary.Unknown;
    // The summary is only a value associated with the current owner-thread
    // observation. Marked staleness must not expose a previous positive row.
    internal PhysicalSurfaceSummary Physical=>OnThread&&Live&&_observed!=null&&
        _store.Revision!=default&&_stamp==SceneMutationStamp.Read()?
        _physical:PhysicalSurfaceSummary.Unknown;
    private bool OnThread=>Environment.CurrentManagedThreadId==_thread;
    private bool Live=>SceneDb.Scenes.Valid(_scene)&&SceneDb.SceneIsWorld[_scene.Index];
    internal SceneSpatialReference(ulong session,DbId scene,Vector3 lo,Vector3 hi)
    { _session=session;_scene=scene;_lo=lo;_hi=hi;_store=new(session,scene.Value,lo,hi); }
    private GeometryRevision Refuse()
    { _store.Invalidate();_observed=null;_physical=PhysicalSurfaceSummary.Unknown;ObservedGaps=GeometryGap.SceneInventory|GeometryGap.Dynamic;return default; }

    internal GeometryGap ObservedGaps { get; private set; }=GeometryGap.SceneInventory|GeometryGap.Dynamic;
    internal GeometryRevision Refresh(Action? between=null,bool physical=false,bool foldedOnly=false)
    {
        if(!OnThread)return default;
        _physical=PhysicalSurfaceSummary.Unknown;
        if(!Live||_session==0||_revision==ulong.MaxValue||(foldedOnly&&physical))return Refuse();
        // HitFeed.Sync may compose on the first scan. The second must
        // reproduce the first without subsequent marked mutation.
        var first=foldedOnly?CameraDrawReference.ScanFoldedObstacles(_scene,_lo,_hi):CameraDrawReference.ScanObstacles(_scene,_lo,_hi);
        var inventory=CameraSceneInventory.Audit(_scene);
        var walkBefore=physical?CameraDrawReference.ScanTileWalkmesh(_scene,_lo,_hi):null;
        var stamp=SceneMutationStamp.Read();
        between?.Invoke();
        var second=foldedOnly?CameraDrawReference.ScanFoldedObstacles(_scene,_lo,_hi):CameraDrawReference.ScanObstacles(_scene,_lo,_hi);
        var after=CameraSceneInventory.Audit(_scene);
        var walkAfter=physical?CameraDrawReference.ScanTileWalkmesh(_scene,_lo,_hi):null;
        var gaps=first.Gaps|inventory.Gaps;
        if(!Live||stamp!=SceneMutationStamp.Read()||!first.SameObservedGeometry(second)||
            !inventory.SameObservation(after)||(gaps&GeometryGap.Budget)!=0)return Refuse();
        var buckets=new List<SpatialTriangle>[CameraSpatialStore.PartitionCount];
        for(int i=0;i<buckets.Length;i++)buckets[i]=new();
        var all=new SpatialTriangle[first.Triangles.Length];int n=0;
        foreach(var t in first.Triangles)
        {
            var entry=new SpatialTriangle(t.Object.Value,t.Part.Value,t.Index,t.Triangle,t.Evidence);
            all[n++]=entry;buckets[CameraSpatialStore.PartitionFor(entry.Object)].Add(entry);
        }
        var next=new SpatialTriangle[buckets.Length][];
        var updates=new List<SpatialPartitionUpdate>();
        for(int i=0;i<next.Length;i++)
        {
            next[i]=buckets[i].ToArray();
            if(_observed==null||!next[i].AsSpan().SequenceEqual(_observed[i]))
                updates.Add(new(i,next[i]));
        }
        var current=_store.Revision;
        var revision=new GeometryRevision(_session,_scene.Value,++_revision);
        bool ok=current!=default&&_observed!=null&&updates.Count>0
            ?_store.Apply(current,revision,updates.ToArray(),gaps)
            :_store.Reset(revision,all,gaps);
        if(!ok||!Live||stamp!=SceneMutationStamp.Read())return Refuse();
        if(walkBefore!=null&&walkAfter!=null&&walkBefore.Same(walkAfter)&&
            (walkBefore.Gaps&GeometryGap.Budget)==0)
            _physical=walkBefore.CompareDraw(first);
        if(!Live||stamp!=SceneMutationStamp.Read())return Refuse();
        _observed=next;_stamp=stamp;ObservedGaps=gaps;return revision;
    }

    // Owner-thread, revision-scoped reviews. A single pose uses a zero
    // length segment of the same envelopes; synthetic pose labels distinguish
    // the two arguments, not two native frames or a certified trajectory.
    internal ActorClearanceReview ReviewActorSample(GeometryRevision revision,uint actor,
        ReadOnlySpan<ActorPartEnvelope> sample,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        ActorClearanceReview Unknown()=>new(ActorContact.Unknown,gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic,0);
        if(!OnThread)return Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Unknown();}
        var key=new ActorPoseKey(_session,_scene.Value,actor,1,1);
        var result=ActorClearanceReference.Review(_store,revision,key,key with { Pose=2 },
            sample,sample,gaps,true,scratch,budget,false);
        if(!Live||_stamp!=SceneMutationStamp.Read()){Refuse();return Unknown();}
        return result;
    }

    // Declared bounds are mathematical inputs. Never construct them from
    // sampled poses alone. The world is still a sampled triangle inventory.
    internal ActorMotionReview ReviewActorInterval(GeometryRevision revision,ActorPoseKey startKey,
        ActorPoseKey endKey,ReadOnlySpan<ActorPartEnvelope> start,ReadOnlySpan<ActorPartEnvelope> end,
        ReadOnlySpan<ActorMotionBound> bounds,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        ActorMotionReview Unknown()=>new(ActorMotionContact.Unknown,gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic,0);
        if(!OnThread)return Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Unknown();}
        var result=ActorMotionReference.Review(_store,revision,startKey,endKey,start,end,bounds,gaps,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read()){Refuse();return Unknown();}
        return result;
    }

    // Caller-declared mathematical trajectory and continuous radius.
    // Never infer this declaration from an observed animation sample.
    internal UnifiedSweepReview ReviewDeclaredEnvelope(GeometryRevision revision,DeclaredEnvelopeSweep declaration,
        ReadOnlySpan<uint> owners,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return UnifiedSweepReference.Unknown(gaps,SpatialQueryKind.Stale);
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return UnifiedSweepReference.Unknown(gaps,SpatialQueryKind.Stale);}
        var result=UnifiedSweepReference.Review(_store,revision,declaration,owners,gaps,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return UnifiedSweepReference.Unknown(result.Gaps,SpatialQueryKind.Stale,result.Work);}
        return result;
    }

    internal ChordReview ReviewObservedChord(GeometryRevision revision,uint actor,NativeRootChord chord,
        ReadOnlySpan<ChordPart> parts,GeometryGap gaps,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return ChordReference.Unknown(gaps);
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return ChordReference.Unknown(gaps);}
        var r=ChordReference.Review(_store,revision,actor,chord,parts,gaps,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read()){Refuse();return ChordReference.Unknown(r.Gaps,r.Work);}
        return r;
    }
    internal CompoundSweepResult ReviewCompound(GeometryRevision revision,uint actor,ActorCompoundSample sample,
        in CameraEnvelope camera,NativeRootChord chord,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return CompoundSweepResult.Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CompoundSweepResult.Unknown();}
        var result=CompoundSweepReference.Review(_store,revision,actor,sample,camera,chord,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CompoundSweepResult.Unknown(result.Gaps,result.Work);}
        return result;
    }
    private bool CurrentForReview(GeometryRevision revision)
    {
        if(!OnThread||revision==default||revision!=_store.Revision)return false;
        if(Live&&_stamp==SceneMutationStamp.Read())return true;
        Refuse();
        return false;
    }

    internal FiniteIntervalResult ReviewFrozenBody(DeclaredFiniteScope scope,FrozenActor pose,
        Vector2 facing,NativeRootChord path,Span<SpatialTriangle> scratch,int budget)
    {
        static FiniteIntervalResult Unknown(int work)=>new(FiniteIntervalKind.Unknown,0,0,0,
            GeometryGap.Dynamic|GeometryGap.Material|GeometryGap.SceneInventory,0,work);
        if(!CurrentForReview(scope.World))return Unknown(0);
        var r=FrozenSceneReview.Body(_store,scope,pose,facing,path,scratch,budget);
        return CurrentForReview(scope.World)?r:Unknown(r.Work);
    }

    internal EyeConstraintResult ReviewEye(GeometryRevision revision,CameraEnvelope desired,
        Vector3 anchor,CameraEnvelope previous,Span<SpatialTriangle> scratch,int budget)
    {
        if(!CurrentForReview(revision))return default;
        var r=desired.ReviewEye(_store,revision,anchor,previous,scratch,budget);
        return CurrentForReview(revision)?r:new(EyeConstraint.Unknown,default,r.Work);
    }

    internal SampledFinitePlan ReviewSampledFiniteMovement(GeometryRevision revision,ActorCompoundSample sample,
        CameraEnvelope camera,Vector3 target,Vector3? witness,Span<SpatialTriangle> scratch,int budget)
    {
        SampledFinitePlan Unknown()=>SampledFinitePlan.Unknown(revision,sample.Root,target,
            sample.Gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic);
        if(!OnThread)return Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Unknown();}
        var plan=SampledFiniteMovement.Review(_store,revision,sample,camera,target,witness,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {
            Refuse();
            return SampledFinitePlan.Unknown(revision,sample.Root,target,
                plan.Slide.Gaps|GeometryGap.Dynamic,plan.Work);
        }
        return plan;
    }
    internal ContactSlideResult ReviewSlide(GeometryRevision revision,uint actor,ActorCompoundSample sample,
        CameraEnvelope camera,Vector3 target,Span<SpatialTriangle> scratch,int budget)
    {
        ContactSlideResult Unknown()=>new(ContactSlideKind.Unknown,sample.Root,0,0,0,
            sample.Gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material);
        if(!OnThread)return Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Unknown();}
        var result=ContactSlideReference.Review(_store,revision,actor,sample,camera,target,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return result with { Kind=ContactSlideKind.Unknown,End=sample.Root };}
        return result;
    }
    internal ContactReliefResult ReviewRelief(GeometryRevision revision,uint actor,ActorCompoundSample sample,
        CameraEnvelope camera,Vector3? declaredClearRoot,Vector3 target,Span<SpatialTriangle> scratch,int budget)
    {
        ContactReliefResult Unknown()=>new(ContactReliefKind.Unknown,sample.Root,0,0,0,0,0,0,0,
            sample.Gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material);
        if(!OnThread)return Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Unknown();}
        var result=ContactReliefReference.Review(_store,revision,actor,sample,camera,declaredClearRoot,target,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return result with { Kind=ContactReliefKind.Unknown,End=sample.Root };}
        return result;
    }
    internal CameraTranslationResult ReviewCameraTranslation(GeometryRevision revision,CameraEnvelope camera,
        Vector3 wish,float skin,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return CameraTranslationReference.Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraTranslationReference.Unknown();}
        var result=CameraTranslationReference.Review(_store,revision,camera,wish,skin,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraTranslationReference.Unknown(result.Gaps,result.Tests,result.Work,result.RequestedContact);}
        return result;
    }
    internal CameraViewSweepResult ReviewCameraView(GeometryRevision revision,CameraProjectionSample a,
        CameraProjectionSample b,CameraViewPath path,float skin,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return CameraViewSweepReference.Unknown(path);
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraViewSweepReference.Unknown(path);}
        var result=CameraViewSweepReference.Review(_store,revision,a,b,path,skin,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraViewSweepReference.Unknown(path,result.Gaps,result.Work,result.Candidates,result.Reserve);}
        return result;
    }
    internal CameraAnimationResult ReviewCameraAnimation(GeometryRevision revision,DeclaredCameraAnimation d,
        Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return CameraAnimationReference.Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraAnimationReference.Unknown();}
        var result=CameraAnimationReference.Review(_store,revision,d,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraAnimationReference.Unknown(result.Gaps,result.Work);}
        return result;
    }
    internal RelativeSweepResult ReviewCameraRelative(GeometryRevision revision,DeclaredCameraAnimation animation,
        long from,long until,ReadOnlySpan<DeclaredObstacleMotion> motions,Span<SpatialTriangle> scratch,int budget)
    {
        if(!OnThread)return CameraRelativeMotionReference.Unknown();
        if(!Live||revision==default||revision!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraRelativeMotionReference.Unknown();}
        if(!CameraAnimationReference.TryReserve(revision,animation,out _,out double radius,out var gaps))
            return CameraRelativeMotionReference.Unknown(gaps);
        var result=CameraRelativeMotionReference.Review(_store,revision,_lo,_hi,
            new(animation.Root.A,animation.Root.D,radius,from,until),motions,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read())
        {Refuse();return CameraRelativeMotionReference.Unknown(result.Gaps,result.Work);}
        return result;
    }
    // Cold adapter over the actual frame record type. The caller must
    // supply the final folded view and native observation; this method is
    // not wired to Publish and cannot attest that the frame was consumed.
    internal CameraTrajectoryResult ReviewCameraTrajectory(CameraTrajectoryScope scope,CoordinatedDriveReview drive,
        DeclaredCameraAnimation animation,RenderSnapshot.Frame frame,Vector3 finalRoot,
        ReadOnlySpan<DeclaredObstacleMotion> motions,Span<SpatialTriangle> scratch,int budget)
    {
        CameraTrajectoryResult Refused()=>CameraTrajectoryReference.Unknown(CameraTrajectoryGap.Scope,drive.State.Handoff.Gaps);
        if(!OnThread)return Refused();
        if(!Live||scope.World!=_store.Revision||_stamp!=SceneMutationStamp.Read())
        {Refuse();return Refused();}
        var camera=new DbId(scope.Camera);var body=new DbId(scope.Body);
        bool Current()=>SceneDb.Cameras.Valid(camera)&&SceneDb.Objects.Valid(body)&&
            SceneDb.CamScene[camera.Index]==_scene&&SceneDb.CamFollow[camera.Index]==body&&
            SceneDb.ObjScene[body.Index]==_scene&&frame.Index==RenderSnapshot.FrameSeq;
        if(!Current()||frame.ViewCount<=0||frame.ViewCount>frame.Views.Length||frame.ViewCount>64)return Refused();
        long cameraMark=SceneDb.Cameras.MarkClock;
        Span<FinalCameraView> views=stackalloc FinalCameraView[frame.ViewCount];
        for(int i=0;i<views.Length;i++)
        {
            ref var v=ref frame.Views[i];
            views[i]=new(v.Scene.Value,v.Camera.Value,v.World,v.Perspective,new(v.CamPos,v.View,v.Proj));
        }
        var result=CameraTrajectoryReference.Review(_store,_lo,_hi,scope,drive,animation,frame.Index,finalRoot,
            views,motions,scratch,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read()||cameraMark!=SceneDb.Cameras.MarkClock||!Current())
        {Refuse();return Refused();}
        if(frame.ViewCount!=views.Length)return Refused();
        for(int i=0;i<views.Length;i++)
        {
            ref var v=ref frame.Views[i];
            if(views[i]!=new FinalCameraView(v.Scene.Value,v.Camera.Value,v.World,v.Perspective,
                new(v.CamPos,v.View,v.Proj)))return Refused();
        }
        return result;
    }
    // Cold owner-thread association only. A revision must have been observed
    // in the SAME producer frame; normalizing a later scan into an older
    // frame would create fictitious provenance. No refresh or authorization.
    internal bool MatchesRetiredGeometry(GeometryRevision revision,in FramePublicationReceipt receipt)
    {
        if(!OnThread||!Live||!receipt.WorldListAcceptanceObserved||!receipt.MarkedGeometryStable||
            !receipt.Intent.Associated||receipt.Intent.Value.Scene!=_scene||revision==default||
            revision!=_store.Revision||_observed==null||_stamp!=receipt.Geometry.Scene||
            RenderSnapshot.FrameSeq!=receipt.Frame+1)return false;
        var latest=RenderSnapshot.LastEvidence;
        return latest==receipt&&FoldedGeometryMarks.Read(receipt.Frame)==receipt.Geometry;
    }
    internal SpatialQuery Query(GeometryRevision revision,Vector3 lo,Vector3 hi,
        Span<SpatialTriangle> output,int budget)
    {
        SpatialQuery Stale()=>new(SpatialQueryKind.Stale,0,0,GeometryGap.SceneInventory|GeometryGap.Dynamic);
        if(!OnThread)return Stale();
        if(!Live||_stamp!=SceneMutationStamp.Read()){Refuse();return Stale();}
        var q=_store.Query(revision,lo,hi,output,budget);
        if(!Live||_stamp!=SceneMutationStamp.Read()){Refuse();return Stale();}
        return q;
    }
}
#endif
