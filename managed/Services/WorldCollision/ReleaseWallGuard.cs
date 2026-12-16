#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Threading;
using CX.Alloy;
using CX.Alloy.Db;
using CX.Alloy.Mdl;
using CX.Engine;
using CX.Framework;
using CX.Services.Anim;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

// Opt-in positive-only approach veto. Capture on the native input thread,
// independently of diagnostic camera review. No sample is a native permit.
internal static class ReleaseWallGuard
{
    private const int CaptureBudget=262144,FaceBudget=8192;
    private readonly record struct FaceRow(DbId Part,DbId Owner,int Index,int Surface,MotionTriangle Triangle);
    private sealed record Sample(long Serial,nint Player,nint Area,uint ActorId,uint AreaId,DbId Scene,DbId Body,
        long Frame,long Tick,Vector3 Root,Vector3 Facing,SceneMutationStamp Marks,TemporalPoseStamp Pose,
        long Attachment,SampleBodyBox[] Boxes,int Direct,FaceRow[] Rows,MotionTriangle[] Faces,
        CameraEnvelope? Eye,CameraEnvelope? ClearEye,ExtenderLog Log);
    internal readonly record struct Candidate(long Serial,ReleaseWallBracket Bracket,Vector3 Desired,float Height,
        nint Path=0,float Radius=0);
    // Value-only handoff. No renderer object, array or client pointer leaves its owner.
    private static Rc3ContactReceipt? _rc3Contact;
    private static readonly Rc3ContactExchange Rc3Exchange=new();
    internal static Rc3ContactExchange.State Rc3Read()=>Rc3Exchange.Read();
    internal static bool Rc3Current(Rc3ContactExchange.State state)=>Rc3Exchange.Current(state);
    internal static void RevokeRc3Window(){if(EmbeddedHostDriveTrace.Rc3WindowEnabled)
        {
            if(Rc3Exchange.Read().Window!=null)EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ReceiptRevoked);
            Rc3Exchange.Revoke();
        }}
    internal static void PublishRc3Window(uint actor,uint area,long epoch,long input)
    {
        if(!EmbeddedHostDriveTrace.Rc3WindowEnabled||input<=0)return;
        var ticket=Rc3Exchange.Read();
        var r=Volatile.Read(ref _rc3Contact);var s=_sample;
        try
        {
            if(r==null){EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ReceiptAbsent);return;}
            if(s==null||s.Serial!=r.Sample||r.Actor!=actor||r.Area!=area||r.Epoch!=epoch||
                r.Schedule<=0||r.Schedule!=EmbeddedHostDriveTrace.Rc3ClientSchedule||
                !CurrentRc3Contact(r)){EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ReceiptStale);return;}
            var w=new Rc3ContactWindow(r,input,s.Boxes,s.Faces[r.Bracket.Face],s.Eye,s.ClearEye);
            if(CurrentRc3Contact(r)&&Rc3Exchange.Publish(ticket,w))
                EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ReceiptPublished);
            else EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ReceiptStale);
        }
        catch(Exception){/* Never publish an incomplete copy. */}
    }
    [ThreadStatic] private static Sample? _sample;
    [ThreadStatic] private static long _serial;
    [ThreadStatic] private static int _stops;
    [ThreadStatic] private static long _attemptFrame, _nextReport,_rc3HostCaptureSchedule;
    [ThreadStatic] private static bool _attempted;
    [ThreadStatic] private static string? _captureStatus;
    [ThreadStatic] private static int _attempts, _captures, _stale, _noBracket, _bodySamples, _eyeSamples;

    internal static void Invalidate(){RevokeRc3Window();_sample=null;_attempted=false;Volatile.Write(ref _rc3Contact,null);}
    private static SceneMutationStamp Marks()=>SceneMutationStamp.Read() with {Frame=0};
    private static bool Touches(in MotionTriangle t,Vector3 lo,Vector3 hi)
    {
        var a=Vector3.Min(t.A,Vector3.Min(t.B,t.C));var b=Vector3.Max(t.A,Vector3.Max(t.B,t.C));
        return a.X<=hi.X&&b.X>=lo.X&&a.Y<=hi.Y&&b.Y>=lo.Y&&a.Z<=hi.Z&&b.Z>=lo.Z;
    }
    private static MeshDef? Walkmesh(DbId scene,DbId part,out DbId owner)
    {
        owner=default;
        if(!SceneDb.Parts.Valid(part))return null;
        int p=part.Index;owner=SceneDb.PartObj[p];
        if(!SceneDb.Objects.Valid(owner)||SceneDb.ObjScene[owner.Index]!=scene||
            !SceneDb.HitObjStatic[owner.Index]||!SceneDb.ObjAttachTo[owner.Index].IsNull||
            (SceneDb.HitObjClass[owner.Index]&HitTest.ClassTile)==0||
            SceneDb.PartMerged[p]||SceneDb.PartModel[p] is not { } model||
            (uint)SceneDb.PartNode[p]>=(uint)model.Nodes.Length)return null;
        var node=model.Nodes[SceneDb.PartNode[p]];
        return node.Kind==NodeKind.Aabb&&node.Mesh is {WalkMesh:true,Render:false} mesh?mesh:null;
    }
    private static bool ReadFace(MeshDef mesh,DbId part,int index,out MotionTriangle t)
    {
        t=default;
        if((uint)index>=(uint)mesh.Faces.Length)return false;
        var f=mesh.Faces[index];
        return PhysicalSurfaceReference.TryFace(mesh.Positions,f.V0,f.V1,f.V2,
            f.Surface,SceneDb.PartWorld[part.Index],out t);
    }
    // Partial inventory is a positive witness only. Prefer nearby finite
    // faces; missing or skipped faces never imply that movement is clear.
    private static float Distance2(in MotionTriangle t,Vector3 root)
    {
        var lo=Vector3.Min(t.A,Vector3.Min(t.B,t.C));
        var hi=Vector3.Max(t.A,Vector3.Max(t.B,t.C));
        var p=Vector3.Clamp(root,lo,hi);
        return (p.X-root.X)*(p.X-root.X)+(p.Y-root.Y)*(p.Y-root.Y);
    }
    private static bool ReadWalls(DbId scene,Vector3 root,Span<FaceRow> rows,out int count)
    {
        count=0;
        Vector3 lo=root-new Vector3(2,2,.1f),hi=root+new Vector3(2,2,3.5f);
        Span<DbId> primary=stackalloc DbId[16];
        if(!WalkCells.TryPrimaryParts(scene,lo,hi,primary,out int parts))return false;
        Span<sbyte> surfaces=stackalloc sbyte[64];surfaces.Clear();
        int work=0;
        foreach(var part in primary[..parts])
        {
            var mesh=Walkmesh(scene,part,out var owner);
            if(mesh==null)continue;
            for(int i=0;i<mesh.Faces.Length;i++)
            {
                if(++work>FaceBudget)return count>0;
                int surface=mesh.Faces[i].Surface;
                if((uint)surface>=64||!ReadFace(mesh,part,i,out var t)||
                    !Touches(t,lo,hi)||ReleaseWallPolicy.Axis(t)<0)continue;
                if(surfaces[surface]==0)
                    surfaces[surface]=(sbyte)(JumpTerrainRules.TryWalkable(surface,out bool walkable)&&!walkable?1:-1);
                if(surfaces[surface]!=1)continue;
                var row=new FaceRow(part,owner,i,surface,t);
                if(count<rows.Length)rows[count++]=row;
                else
                {
                    int far=0;float worst=Distance2(rows[0].Triangle,root);
                    for(int j=1;j<count;j++)
                    {
                        float d=Distance2(rows[j].Triangle,root);
                        if(d>worst){far=j;worst=d;}
                    }
                    if(Distance2(t,root)<worst)rows[far]=row;
                }
            }
        }
        return count>0;
    }
    private static bool Enabled(int first,int p,DbId body)
    {
        for(int at=p;at!=-1;at=SceneDb.PartParent[at])
            if(at<first||at>p||!SceneDb.Parts.LiveAt(at)||SceneDb.PartObj[at]!=body||
                !SceneDb.PartEnabled[at]||SceneDb.PartParent[at]>=at)return false;
        return true;
    }

    // Numeric witnesses from the effective mesh arena, including validated
    // skin palettes and composed pieces. Bounded rider traversal; never
    // infer a weapon/physics role from a node name or traverse the scene.
    private static bool ReadBoxes(DbId scene,DbId body,Vector3 root,Span<SampleBodyBox> boxes,out int count,out int direct,bool independentOnly=false)
    {
        direct=count=0;int work=0,links=0,parts=0;
        int limit=independentOnly?32768:CaptureBudget;
        Span<DbId> owners=stackalloc DbId[32];owners[0]=body;int ownersCount=1;
        Span<Matrix4x4> palette=stackalloc Matrix4x4[64];
        for(int o=0;o<ownersCount;o++)
        {
            var owner=owners[o];
            for(int k=SceneDb.FirstRider(owner.Index);k!=0&&links<64;k=SceneDb.NextRider(k-1))
            {
                links++;int child=k-1;
                if(!SceneDb.Objects.LiveAt(child)||SceneDb.RiderParent(child)!=owner)continue;
                var id=SceneDb.Objects.IdAt(child);
                var kind=ActorAttachmentPolicy.Observe(scene,body,id).Kind;
                if(kind!=ActorAttachmentKind.ComposedPiece&&
                    !(independentOnly&&kind==ActorAttachmentKind.IndependentAttachment))continue;
                if(ownersCount<owners.Length&&!owners[..ownersCount].Contains(id))owners[ownersCount++]=id;
            }
            if(independentOnly&&(o==0||ActorAttachmentPolicy.Observe(scene,body,owner).Kind!=
                ActorAttachmentKind.IndependentAttachment))continue;
            int first=SceneDb.ObjPartFirst[owner.Index],n=SceneDb.ObjPartCount[owner.Index];
            if(first<0||n<=0||n>512||(long)first+n>SceneDb.Parts.High)continue;
            for(int p=first;p<first+n;p++)
            {
                if(++parts>1024||count==boxes.Length||work>=limit)return count>0;
                if(!Enabled(first,p,owner)||SceneDb.PartMerged[p]||
                    SceneDb.PartModel[p] is not { } model||model.Refusals!=0||
                    (uint)SceneDb.PartNode[p]>=(uint)model.Nodes.Length)continue;
                var node=model.Nodes[SceneDb.PartNode[p]];bool skin=node.Kind==NodeKind.Skin;
                if(!skin&&(node.Kind!=NodeKind.TriMesh||SceneDb.PartBoneBase[p]>=0||
                    SceneDb.PartMeshDef[p] is not {Render:true,WalkMesh:false}))continue;
                int recipe=SceneDb.PartRecipe[p];var mtr=SceneDb.PartMtr[p];
                if(!DrawRecipe.Held(recipe)||
                    (!skin&&!ReferenceEquals(DrawRecipe.Mesh(recipe),SceneDb.PartMeshDef[p]))||
                    ((DrawRecipe.Flags(recipe)&RecipeFlag.Skinned)!=0)!=skin||
                    (DrawRecipe.Flags(recipe)&(RecipeFlag.Dangly|RecipeFlag.AnimMesh|RecipeFlag.Wash|RecipeFlag.Beaming))!=0||
                    (mtr!=null&&(mtr.ShaderVs.Length!=0||mtr.ShaderFs.Length!=0||mtr.ShaderGs.Length!=0)))continue;
                int bone=SceneDb.PartBoneBase[p];var id=SceneDb.Parts.IdAt(p);
                DbBoneEvidence evidence=default;
                if(skin&&(!AlloyRenderer.TryDbBoneEvidence(bone,id.Value,out evidence)||
                    !AlloyRenderer.CopyDbSkinPalette(bone,palette)))continue;
                uint gen=DrawRecipe.Gen(recipe);int range=DrawRecipe.Range(recipe);
                var world=SceneDb.PartWorld[p];
                if(!MeshArena.HostNumericBounds(range,skin,palette,world,root,ref work,limit,
                    out _,out int rg,out var lo,out var hi,skipOversized:true))continue;
                var box=new SampleBodyBox(lo,hi,true);
                if(!box.Supported||!MeshArena.HostRangeMatches(range,rg)||!DrawRecipe.Held(recipe)||
                    DrawRecipe.Gen(recipe)!=gen||DrawRecipe.Range(recipe)!=range||
                    !SceneDb.Parts.Valid(id)||SceneDb.PartObj[p]!=owner||SceneDb.PartRecipe[p]!=recipe||
                    SceneDb.PartWorld[p]!=world||(skin&&(SceneDb.PartBoneBase[p]!=bone||
                    !AlloyRenderer.DbBoneEvidenceMatches(bone,evidence,palette))))continue;
                boxes[count++]=box;
                if(o==0)direct++;
            }
        }
        return count>0;
    }
    private static void Capture(nint player,nint area,DbId scene,DbId body,Vector3 root,long frame,ExtenderLog log)
    {
        RevokeRc3Window();_sample=null;Volatile.Write(ref _rc3Contact,null);_attempts++;_captureStatus="identity";
        if(!EmbeddedHostDriveTrace.WallGuardReady)return;
        try
        {
            if(player==0||area==0||CameraService.PlayerCreature()!=player||
                !SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index]||
                !SceneDb.Objects.Valid(body)||SceneDb.ObjScene[body.Index]!=scene||
                SceneDb.ObjFacade[body.Index]!=PoseService.GobOf(player)||
                SceneDb.ObjWorld[body.Index].Translation!=root||
                !SampleBodyBox.Point(root)||JumpPositionService.AirborneFor(player))return;
            _captureStatus="native_root";
            var actor=new CNWCObject(player);var creature=new CNWCCreature(player);
            if(actor.AreaPtr!=area||actor.Position!=root||creature.PathFromServer!=0||creature.CorrectionMs!=0)return;
            _captureStatus="pose_owner";
            var marks=Marks();var pose=DbAnim.ReadTemporalPose(body);long attachment=DbAnim.AttachmentRevision;
            if(pose.Owner!=body.Value||pose.End<=0||pose.Thread!=Environment.CurrentManagedThreadId)return;
            _captureStatus="wall_inventory";
            Span<FaceRow> rows=stackalloc FaceRow[ReleaseWallPolicy.MaxFaces];
            if(!ReadWalls(scene,root,rows,out int faces))return;
            _captureStatus="body_or_eye_inventory";
            Span<SampleBodyBox> boxes=stackalloc SampleBodyBox[ReleaseWallPolicy.MaxBoxes];
            bool bodyReady=ReadBoxes(scene,body,root,boxes,out int count,out int direct);
            bool eyeReady=CameraMotionReview.TryWallEye(player,area,scene,body,root,out var eye,out var clearEye);
            if(!bodyReady&&!eyeReady)return;
            _captureStatus="capture_changed";
            if(Marks()!=marks||DbAnim.ReadTemporalPose(body)!=pose||DbAnim.AttachmentRevision!=attachment||
                CameraService.PlayerCreature()!=player||actor.Position!=root||actor.AreaPtr!=area)return;
            var triangles=new MotionTriangle[faces];for(int i=0;i<faces;i++)triangles[i]=rows[i].Triangle;
            _sample=new(++_serial,player,area,actor.Id,new CNWCArea(area).Id,scene,body,frame,Environment.TickCount64,
                root,actor.Orientation,marks,pose,attachment,boxes[..count].ToArray(),direct,rows[..faces].ToArray(),triangles,
                eyeReady?eye:null,eyeReady?clearEye:null,log);
            _captures++;if(bodyReady)_bodySamples++;if(eyeReady)_eyeSamples++;
            _captureStatus=bodyReady?(eyeReady?"body_and_eye":"body_only"):"eye_only";
        }
        catch(Exception){_sample=null;_captureStatus="capture_fault";}
    }
    private static bool SampleCurrent(Sample s)
    {
        long now=Environment.TickCount64;
        if(!ReferenceEquals(_sample,s)||!EmbeddedHostDriveTrace.WallGuardReady||
            now<s.Tick||now-s.Tick>=100||CameraService.PlayerCreature()!=s.Player||
            RenderSnapshot.FrameSeq!=s.Frame||
            !SceneDb.Scenes.Valid(s.Scene)||!SceneDb.Objects.Valid(s.Body)||
            SceneDb.ObjScene[s.Body.Index]!=s.Scene||SceneDb.ObjFacade[s.Body.Index]!=PoseService.GobOf(s.Player)||
            SceneDb.ObjWorld[s.Body.Index].Translation!=s.Root||Marks()!=s.Marks||
            DbAnim.ReadTemporalPose(s.Body)!=s.Pose||DbAnim.AttachmentRevision!=s.Attachment)return false;
        if(s.Eye is { } expected&&(!CameraMotionReview.TryWallEye(s.Player,s.Area,s.Scene,s.Body,s.Root,
            out var eye,out var reference)||!eye.Equals(expected)||!Nullable.Equals(reference,s.ClearEye)))return false;
        var actor=new CNWCObject(s.Player);var c=new CNWCCreature(s.Player);
        return actor.Id==s.ActorId&&actor.AreaPtr==s.Area&&new CNWCArea(s.Area).Id==s.AreaId&&
            actor.Position==s.Root&&actor.Orientation==s.Facing&&c.PathFromServer==0&&c.CorrectionMs==0&&
            !JumpPositionService.AirborneFor(s.Player);
    }
    // Arrays belong to one completed capture and are never mutated.
    // This record cannot be used by the receipt or reconciliation APIs.
    internal sealed record Observation(long Tick,Vector3 Root,Vector3 Facing,
        SampleBodyBox[] Boxes,int Direct,SampleBodyBox[] Independent,MotionTriangle[] Faces,CameraEnvelope? Eye);
    internal static Observation? ObserveInput(nint player,nint area,uint actorId,uint areaId)
    {
        try
        {
            var s=_sample;
            if(s==null||s.Player!=player||s.Area!=area||s.ActorId!=actorId||s.AreaId!=areaId)
            {EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.InventoryAbsent);return null;}
            if(!SampleCurrent(s))
            {EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.InventoryChanged);return null;}
            // Keep attachments outside the input-veto sample and its work budget.
            Span<SampleBodyBox> extra=stackalloc SampleBodyBox[8];
            ReadBoxes(s.Scene,s.Body,s.Root,extra,out int attached,out _,independentOnly:true);
            if(!SampleCurrent(s))
            {EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.InventoryChanged);return null;}
            EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.InventoryCopied);
            return new(s.Tick,s.Root,s.Facing,s.Boxes,s.Direct,extra[..attached].ToArray(),s.Faces,s.Eye);
        }
        catch(Exception){EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.InventoryFault);return null;}
    }

    private static bool FaceCurrent(Sample s,int index)
    {
        if((uint)index>=(uint)s.Rows.Length)return false;
        var r=s.Rows[index];
        var mesh=Walkmesh(s.Scene,r.Part,out var owner);
        if(mesh==null||owner!=r.Owner||(uint)r.Index>=(uint)mesh.Faces.Length||
            mesh.Faces[r.Index].Surface!=r.Surface||!ReadFace(mesh,r.Part,r.Index,out var t)||t!=r.Triangle)return false;
        Span<DbId> parts=stackalloc DbId[16];
        if(!WalkCells.TryPrimaryParts(s.Scene,s.Root-new Vector3(2,2,.1f),
            s.Root+new Vector3(2,2,3.5f),parts,out int count))return false;
        foreach(var p in parts[..count])if(p==r.Part)return true;
        return false;
    }
    internal static bool TryFind(nint player,nint area,Vector3 actual,Vector3 desired,Vector2 wish,
        float distance,float height,ExtenderLog? log,out Candidate candidate,bool routeSelection=false,bool clientOverlap=false)
    {
        candidate=default;
        if(log==null||!EmbeddedHostDriveTrace.WallGuardReady)return false;
        try
        {
            long frame=RenderSnapshot.FrameSeq;
            var s=_sample;
            if(s==null||s.Player!=player||s.Area!=area||actual!=s.Root||!SampleCurrent(s))
            {
                if(s!=null)_stale++;
                RevokeRc3Window();_sample=null;Volatile.Write(ref _rc3Contact,null);
                // At most one capture per frame even if multiple axes are probed.
                if(!_attempted||_attemptFrame!=frame)
                {
                    _attempted=true;_attemptFrame=frame;
                    var scope=JumpTerrainRules.Scope(CameraService.Module(),player);
                    if(scope.Area==area&&scope.Scene!=0)
                        Capture(player,area,new DbId(scope.Scene),FirstPersonVisibility.TrackedBody,actual,frame,log);
                    else _captureStatus="scope";
                }
                s=_sample;
            }
            long now=Environment.TickCount64;
            if(now>=_nextReport)
            {
                _nextReport=now+1000;
                log.Info($"[efp-wall] capture={_captureStatus??"unavailable"} attempts={_attempts} ready={_captures} body={_bodySamples} eye={_eyeSamples} stale={_stale} no_bracket={_noBracket} stops={_stops}");
            }
            if(s==null||s.Player!=player||s.Area!=area||actual!=s.Root||!SampleCurrent(s))return false;
            if(!ReleaseWallPolicy.TryFind(s.Boxes,s.Faces,actual,desired,wish,distance,height,out var bracket,s.Eye,s.ClearEye,routeSelection))
            {
                // Keyboard preflight only; do not reuse this proof in the
                // native route-selection adapter, which lacks the outward probe.
                if(!clientOverlap||routeSelection||actual!=desired||!EmbeddedHostDriveTrace.Rc3WindowEnabled||
                    EmbeddedHostDriveTrace.Rc3ClientSchedule<=0||
                    !Rc3OverlapPolicy.TryFind(s.Boxes,s.Faces,actual,wish*distance,height,out bracket)||
                    !Rc3HostStepPolicy.TileBracket(actual,wish*distance,bracket,out _,out _))
                {_noBracket++;return false;}
                EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ClientOverlapCandidate);
            }
            if(!FaceCurrent(s,bracket.Face)||!JumpTerrainRules.TryWalkable(s.Rows[bracket.Face].Surface,out bool walkable)||
                walkable||!SampleCurrent(s))return false;
            candidate=new(s.Serial,bracket,desired,height);return true;
        }
        catch(Exception){return false;}
    }
    internal static bool Current(Candidate candidate)
    {
        var s=_sample;
        try{return s!=null&&s.Serial==candidate.Serial&&SampleCurrent(s)&&FaceCurrent(s,candidate.Bracket.Face);}
        catch(Exception){return false;}
    }
    // Same owner, inside the observed server phase of the current Update.
    // Unlike NoteStop this does not require a client-side blocked decision.
    // No native queries here: first identify positive finite geometry.
    internal static bool TryRc3LiveCandidate(uint actor,uint area,long epoch,long schedule,
        Vector3 root,Vector3 facing,Vector2 delta,ExtenderLog? log,out Candidate candidate)
    {
        candidate=default;
        if(log==null||epoch<=0||epoch!=EmbeddedHostDriveTrace.Rc3ContactEpoch||
            !EmbeddedHostDriveTrace.Rc3HostSchedule(schedule)||!Rc3HostStepPolicy.StepLength(delta.Length()))return false;
        try
        {
            nint player=CameraService.PlayerCreature();
            if(player==0)return false;
            var obj=new CNWCObject(player);var c=new CNWCCreature(player);nint localArea=obj.AreaPtr;
            if(localArea==0||obj.Id!=actor||new CNWCArea(localArea).Id!=area||
                obj.Position!=root||obj.Orientation!=facing||c.DesiredPos!=root||
                c.PathFromServer!=0||c.CorrectionMs!=0||JumpPositionService.AirborneFor(player)||
                !CameraDriveService.M11KeyboardPath(player,localArea,out bool stopped)||stopped)
            {EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.ClientOriginMiss);return false;}
            var path=c.Pathfind;
            if(path.IsNull)return false;
            float height=path.SpaceArgs[1],radius=path.SpaceArgs[0];
            if(!float.IsFinite(radius)||radius<0)return false;
            var s=_sample;
            if(s==null||s.Player!=player||s.Area!=localArea||!SampleCurrent(s))
            {
                // At most one extra bounded capture per scheduled host phase.
                if(_rc3HostCaptureSchedule==schedule)return false;
                _rc3HostCaptureSchedule=schedule;
                var scope=JumpTerrainRules.Scope(CameraService.Module(),player);
                if(scope.Area!=localArea||scope.Scene==0)return false;
                Capture(player,localArea,new DbId(scope.Scene),FirstPersonVisibility.TrackedBody,root,
                    RenderSnapshot.FrameSeq,log);
                s=_sample;
            }
            if(s==null||s.ActorId!=actor||s.AreaId!=area||s.Root!=root||s.Facing!=facing||!SampleCurrent(s))
            {EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.SampleMiss);return false;}
            EmbeddedHostDriveTrace.Rc3Count(Rc3Metric.SampleCurrent);
            float length=delta.Length();
            if(!ReleaseWallPolicy.TryFind(s.Boxes,s.Faces,root,root,delta/length,length,height,out var bracket,
                s.Eye,s.ClearEye,routeSelection:true)&&
                !Rc3OverlapPolicy.TryFind(s.Boxes,s.Faces,root,delta,height,out bracket))return false;
            candidate=new(s.Serial,bracket,root,height,path.Ptr,radius);
            return CurrentRc3LiveCandidate(candidate,epoch,schedule);
        }
        catch(Exception){return false;}
    }

    internal static bool CurrentRc3LiveCandidate(Candidate candidate,long epoch,long schedule)
    {
        var s=_sample;
        if(s==null||s.Serial!=candidate.Serial||candidate.Desired!=s.Root||
            epoch!=EmbeddedHostDriveTrace.Rc3ContactEpoch||!EmbeddedHostDriveTrace.Rc3HostSchedule(schedule)||
            !Current(candidate))return false;
        var c=new CNWCCreature(s.Player);var path=c.Pathfind;
        return !path.IsNull&&candidate.Path!=0&&path.Ptr==candidate.Path&&path.SpaceArgs[0]==candidate.Radius&&
            path.SpaceArgs[1]==candidate.Height&&c.DesiredPos==s.Root&&
            CameraDriveService.M11KeyboardPath(s.Player,s.Area,out bool stopped)&&!stopped&&
            JumpTerrainRules.TryWalkable(s.Rows[candidate.Bracket.Face].Surface,out bool walkable)&&!walkable&&
            Current(candidate)&&EmbeddedHostDriveTrace.Rc3HostSchedule(schedule);
    }

    // The relief proof used every supplied face, not only its bracket.
    // Revalidate the complete *sampled* inventory on the owning thread.
    private static bool CurrentSampleFaces(Candidate candidate)
    {
        var s=_sample;
        if(s==null||candidate.Desired!=s.Root||!Current(candidate))return false;
        for(int i=0;i<s.Rows.Length;i++)if(!FaceCurrent(s,i)||
            !JumpTerrainRules.TryWalkable(s.Rows[i].Surface,out bool walkable)||walkable)return false;
        return Current(candidate)&&ReferenceEquals(_sample,s);
    }
    internal static bool CurrentRc3ClientOverlap(Candidate candidate,long schedule)
    {
        try{return EmbeddedHostDriveTrace.Rc3WindowEnabled&&schedule>0&&
            EmbeddedHostDriveTrace.Rc3ClientSchedule==schedule&&candidate.Bracket.ReliefWitness.HasValue&&CurrentSampleFaces(candidate)&&
            EmbeddedHostDriveTrace.Rc3ClientSchedule==schedule;}
        catch(Exception){return false;}
    }
    internal static bool CurrentRc3OverlapInventory(Candidate candidate,long epoch,long schedule)
        =>candidate.Bracket.ReliefWitness.HasValue&&CurrentRc3LiveCandidate(candidate,epoch,schedule)&&CurrentSampleFaces(candidate)&&
            CurrentRc3LiveCandidate(candidate,epoch,schedule);

    internal static bool CurrentRc3Slide(Candidate candidate,long schedule)
    {
        try{return EmbeddedHostDriveTrace.Rc3SlideReady&&schedule>0&&
            EmbeddedHostDriveTrace.Rc3ClientSchedule==schedule&&!candidate.Bracket.ReliefWitness.HasValue&&
            CurrentSampleFaces(candidate)&&EmbeddedHostDriveTrace.Rc3ClientSchedule==schedule;}
        catch(Exception){return false;}
    }
    internal static bool TryRc3Slide(Candidate candidate,Vector3 root,Vector2 right,Vector2 wireRight,
        float f,float s,float distance,out GroundInputChoice choice,out Vector2 direction)
    {
        choice=default;direction=default;
        var sample=_sample;long schedule=EmbeddedHostDriveTrace.Rc3ClientSchedule;
        return sample!=null&&sample.Root==root&&CurrentRc3Slide(candidate,schedule)&&
            Rc3SlidePolicy.TrySelect(sample.Boxes,sample.Faces,sample.Eye,sample.ClearEye,root,
                right,wireRight,f,s,distance,candidate.Height,candidate.Bracket,out choice,out direction)&&
            CurrentRc3Slide(candidate,schedule);
    }

    // Only called after the owning host adapter attests the native bracket.
    internal static bool PublishRc3LiveCandidate(Candidate candidate,long epoch,long schedule,long input,
        out Rc3ContactReceipt? receipt)
    {
        receipt=null;
        var s=_sample;var ticket=Rc3Exchange.Read();
        if(s==null||input<=0||!CurrentRc3LiveCandidate(candidate,epoch,schedule))return false;
        var r=new Rc3ContactReceipt(s.Serial,Environment.CurrentManagedThreadId,s.ActorId,s.AreaId,
            epoch,s.Tick,s.Root,s.Facing,candidate.Height,candidate.Bracket,schedule,HostTile:true);
        var window=new Rc3ContactWindow(r,input,s.Boxes,s.Faces[candidate.Bracket.Face],s.Eye,s.ClearEye);
        if(!CurrentRc3LiveCandidate(candidate,epoch,schedule)||!Rc3Exchange.Publish(ticket,window))return false;
        Volatile.Write(ref _rc3Contact,r);
        if(!CurrentRc3Contact(r)||!ReferenceEquals(Rc3Exchange.Read().Window,window)||
            !EmbeddedHostDriveTrace.Rc3HostSchedule(schedule))return false;
        receipt=r;return true;
    }

    // Both callers have completed native clear-near/blocked-beyond probes.
    // An old receipt may never authorize a different root, direction or pose.
    internal static bool TryRc3Contact(uint actor,uint area,long epoch,long schedule,Vector3 root,Vector3 facing,
        Vector2 delta,out Rc3ContactReceipt? contact)
    {
        contact=null;
        var r=Volatile.Read(ref _rc3Contact);
        int thread=Environment.CurrentManagedThreadId;
        if(r==null||r.HostTile||schedule<=0||r.Schedule!=schedule||!r.Matches(actor,area,epoch,thread,Environment.TickCount64,root,facing))return false;
        // Source-owned revalidation only: never dereference a client DB from another thread.
        var s=_sample;
        if(s==null||s.Serial!=r.Sample||!CurrentRc3Contact(r))return false;
        float length=delta.Length();
        if(!Rc3HostStepPolicy.StepLength(length)||!ReleaseWallPolicy.TryFind(s.Boxes,s.Faces,root,root,
            delta/length,length,r.Height,out var bracket,s.Eye,s.ClearEye,routeSelection:true)||
            bracket!=r.Bracket||!CurrentRc3Contact(r))return false;
        contact=r;return true;
    }
    internal static bool CurrentRc3Contact(Rc3ContactReceipt r)
    {
        if(r.Thread!=Environment.CurrentManagedThreadId||!ReferenceEquals(Volatile.Read(ref _rc3Contact),r))return false;
        var s=_sample;
        if(s==null||s.Serial!=r.Sample||!SampleCurrent(s))return false;
        var c=new CNWCCreature(s.Player);var path=c.Pathfind;
        if(path.IsNull||path.SpaceArgs[1]!=r.Height)return false;
        return r.Matches(s.ActorId,s.AreaId,EmbeddedHostDriveTrace.Rc3ContactEpoch,
            Environment.CurrentManagedThreadId,Environment.TickCount64,s.Root,s.Facing)&&SampleCurrent(s)&&
            FaceCurrent(s,r.Bracket.Face)&&c.DesiredPos==s.Root&&c.Pathfind.Ptr==path.Ptr&&path.SpaceArgs[1]==r.Height&&
            CameraDriveService.M11KeyboardPath(s.Player,s.Area,out bool stopped)&&!stopped&&
            ReferenceEquals(Volatile.Read(ref _rc3Contact),r);
    }
    internal static void NoteStop(Candidate candidate)
    {
        var s=_sample;
        if(s==null||s.Serial!=candidate.Serial)return;
        try
        {
            long epoch=EmbeddedHostDriveTrace.Rc3ContactEpoch,schedule=EmbeddedHostDriveTrace.Rc3ClientSchedule;
            if(candidate.Bracket.ReliefWitness.HasValue)
            {
                // A local input stop is not a full-inventory host receipt.
                // Leave retirement to the existing scoped native abort/drain.
                RevokeRc3Window();Volatile.Write(ref _rc3Contact,null);
            }
            else if(epoch>0&&schedule>0&&candidate.Desired==s.Root&&new CNWCCreature(s.Player).DesiredPos==s.Root&&Current(candidate))
                Volatile.Write(ref _rc3Contact,new(s.Serial,Environment.CurrentManagedThreadId,s.ActorId,s.AreaId,
                    epoch,s.Tick,s.Root,s.Facing,candidate.Height,candidate.Bracket,schedule));
            EmbeddedHostDriveTrace.PublishRc3ClientWindow();
        }
        catch(Exception){Volatile.Write(ref _rc3Contact,null);}
        if(_stops>=40)return;
        ++_stops;
        try{s.Log.Info($"[efp-wall] sampled approach stop #{_stops} root={s.Root} face={s.Rows[candidate.Bracket.Face].Index} boxes={s.Boxes.Length} wall_faces={s.Rows.Length}");}
        catch(Exception){}
    }
}
#endif
