#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal enum PoseEndpointResult { NotRequested,Incomplete,TemporalRefused,Changed,ObservedEndpoints }
internal readonly record struct PoseEndpointObservation(float From,float To,int Parts,
    Vector3 BeforeRoot,Vector3 AfterRoot,double BeforeRadius,double AfterRadius,int Work,EndpointForwardObservation Forward=default);

public static unsafe partial class DbAnim
{
    private const int EndpointBudget=262144,EndpointNodes=256,EndpointSkins=16;
    private readonly record struct EndpointArm(DbId Scene,DbId Actor,long Frame,long Deadline);
    private readonly record struct EndpointNodeKey(uint Part,uint Owner,uint Parent,int Node,ModelDef Model,
        uint AttachParent,uint Anchor,byte Mode,long Writer,long Run,bool Graft);
    private readonly record struct EndpointNode(EndpointNodeKey Key,Vector3 Pos,Quaternion Rot,float Scale,
        Matrix4x4 World,Matrix4x4 OwnerWorld,float OwnerScale);
    private sealed record EndpointMesh(EnvelopePart Key,int Generation,int BoneBase,DbBoneEvidence Palette,
        Matrix4x4[] Matrices,SkinInfluenceChain[] Chains,double WeightUpper,double Radius,ChordPart Shape);
    private sealed record EndpointSample(Matrix4x4 Root,EndpointNode[] Nodes,EndpointMesh[] Meshes,
        double Radius,int Work);
    private sealed record EndpointPair(TemporalPoseStamp Begin,EndpointSample? Before,
        TemporalPoseStamp End,EndpointSample? After,PoseEndpointResult Status);
    [ThreadStatic] private static EndpointArm _endpointArm;
    [ThreadStatic] private static EndpointPair? _endpointPair;

    // Only the validated diagnostic publication (or fixture) arms one
    // actor. One pending request and one pair per owning thread.
    internal static bool ArmPoseEndpoints(DbId scene,DbId actor)
    {
        ResetPoseEndpoints();
        if(!SceneDb.Objects.Valid(actor)||!SceneDb.Scenes.Valid(scene)||
            SceneDb.ObjScene[actor.Index]!=scene||!SceneDb.SceneIsWorld[scene.Index]||
            (SceneDb.HitObjClass[actor.Index]&HitTest.ClassCharacter)==0)return false;
        _endpointArm=new(scene,actor,RenderSnapshot.FrameSeq,Environment.TickCount64+500);
        return true;
    }
    internal static void DisarmPoseEndpoints()=>_endpointArm=default;
    internal static void ResetPoseEndpoints(){_endpointArm=default;_endpointPair=null;_endpointGrafts=null;}

    private static void BeginEndpointProbe(DbId actor,TemporalPoseStamp pose)
    {
        if(_endpointArm.Actor!=actor)return;
        var arm=_endpointArm;_endpointArm=default;_endpointPair=null;_endpointGrafts=null;
        if(arm.Scene.Value!=pose.Scene||pose.Frame<arm.Frame||pose.Frame-arm.Frame>2||
            Environment.TickCount64>arm.Deadline)return;
        try
        {
            var sample=CaptureEndpoint(arm.Scene,actor);
            _endpointPair=new(pose,sample,default,null,PoseEndpointResult.Incomplete);
            if(sample!=null)_endpointGrafts=new();
        }
        catch(Exception){_endpointPair=null;}
    }
    private static void EndEndpointProbe(DbId actor,TemporalPoseStamp pose)
    {
        var pair=_endpointPair;
        if(pair==null||pair.Begin.Owner!=actor.Value||pair.Begin.Begin!=pose.Begin)return;
        if(pair.Before==null||!ExecutedRun(actor,pose,out _))return;
        try
        {
            var sample=CaptureEndpoint(new DbId(pose.Scene),actor);
            var status=sample==null?PoseEndpointResult.Incomplete:
                SameEndpointGeometry(pair.Before,sample,pose)?PoseEndpointResult.ObservedEndpoints:PoseEndpointResult.Changed;
            _endpointPair=pair with { End=pose,After=sample,Status=status };
        }
        catch(Exception){_endpointPair=null;}
    }

    private static bool ReadEndpointNode(DbId id,out EndpointNode node)
    {
        node=default;
        if(!SceneDb.Parts.Valid(id))return false;
        int p=id.Index,up=SceneDb.PartParent[p];
        var owner=SceneDb.PartObj[p];var model=SceneDb.PartModel[p];
        if(!SceneDb.Objects.Valid(owner)||model==null||
            (up!=-1&&(!SceneDb.Parts.LiveAt(up)||SceneDb.PartObj[up]!=owner)))return false;
        int o=owner.Index,at=SceneDb.ObjAttachPart[o];
        uint anchor=at>=0&&SceneDb.Parts.LiveAt(at)?SceneDb.Parts.IdAt(at).Value:0;
        if(_rigidWriter[o]==long.MaxValue||_runGeneration[o]==long.MaxValue)return false;
        var world=SceneDb.PartWorld[p];var ow=SceneDb.ObjWorld[o];
        var pos=SceneDb.PartPos[p];var rot=SceneDb.PartRot[p];float scale=SceneDb.PartScale[p];
        if(!SkinAffine(world)||!SkinAffine(ow)||!SkinAffine(Build(scale,rot,pos))||
            !float.IsFinite(SceneDb.ObjScale[o]))return false;
        var key=new EndpointNodeKey(id.Value,owner.Value,up<0?0:SceneDb.Parts.IdAt(up).Value,
            SceneDb.PartNode[p],model,SceneDb.ObjAttachTo[o].Value,anchor,SceneDb.ObjAttachMode[o],
            _rigidWriter[o],_runGeneration[o],Grafted(o));
        node=new(key,pos,rot,scale,world,ow,SceneDb.ObjScale[o]);return true;
    }
    private static bool SamePaletteWrite(DbBoneEvidence a,DbBoneEvidence b)=>
        a.Slot==b.Slot&&a.Part==b.Part&&a.Allocation==b.Allocation&&a.Write==b.Write&&a.Pose==b.Pose;
    private static bool SameChains(EndpointMesh a,EndpointMesh b)
    {
        if(a.WeightUpper!=b.WeightUpper||a.Chains.Length!=b.Chains.Length)return false;
        for(int i=0;i<a.Chains.Length;i++)
        {
            var x=a.Chains[i];var y=b.Chains[i];
            if(x.Slot!=y.Slot||x.Owner!=y.Owner||x.Bind!=y.Bind||x.BindRadius!=y.BindRadius||
                !x.Parts.AsSpan().SequenceEqual(y.Parts))return false;
        }
        return true;
    }
    private static bool MeshCurrent(EndpointMesh m)
    {
        var id=new DbId(m.Key.Part);
        if(!SceneDb.Parts.Valid(id)||SceneDb.PartObj[id.Index].Value!=m.Key.Owner||
            SceneDb.PartRecipe[id.Index]!=m.Key.Recipe||!DrawRecipe.Held(m.Key.Recipe)||
            DrawRecipe.Gen(m.Key.Recipe)!=m.Key.Generation||DrawRecipe.Range(m.Key.Recipe)!=m.Key.Range||
            !MeshArena.HostRangeMatches(m.Key.Range,m.Generation)||SceneDb.PartBoneBase[id.Index]!=m.BoneBase)return false;
        if(!m.Key.Skin)return true;
        return AlloyRenderer.TryDbBoneEvidence(m.BoneBase,m.Key.Part,out var current)&&
            SamePaletteWrite(m.Palette,current)&&AlloyRenderer.DbBoneEvidenceMatches(m.BoneBase,current,m.Matrices);
    }

    private static EndpointSample? CaptureEndpoint(DbId scene,DbId actor)
    {
        int work=0,skins=0;
        if(!SceneDb.Objects.Valid(actor)||!SceneDb.Scenes.Valid(scene)||
            SceneDb.ObjScene[actor.Index]!=scene||!SceneDb.SceneIsWorld[scene.Index]||
            !SceneDb.ObjAttachTo[actor.Index].IsNull)return null;
        var stamp=SceneMutationStamp.Read();long attach=AttachmentRevision;
        var root=SceneDb.ObjWorld[actor.Index];
        var ids=new List<uint>();
        if(!SkinAffine(root)||!EnvelopeInventory(scene,actor,ref work,EndpointBudget,out var expected,ids,allowGrafts:true)||
            ids.Count>EndpointNodes)return null;
        var nodes=new EndpointNode[ids.Count];var meshes=new EndpointMesh[expected.Count];double max=0;
        for(int i=0;i<nodes.Length;i++)
            if(!ReadEndpointNode(new DbId(ids[i]),out nodes[i]))return null;
        for(int i=0;i<expected.Count;i++)
        {
            var e=expected[i];var id=new DbId(e.Part);int p=id.Index;
            var mtr=SceneDb.PartMtr[p];
            if(mtr!=null&&(mtr.ShaderVs.Length!=0||mtr.ShaderFs.Length!=0||mtr.ShaderGs.Length!=0))return null;
            if(!TryCommonAnchor(scene,actor,id,ref work,EndpointBudget,out _))return null;
            int at=SceneDb.PartBoneBase[p];
            DbBoneEvidence palette=default;Matrix4x4[] matrices=Array.Empty<Matrix4x4>();
            SkinInfluenceChain[] chains=Array.Empty<SkinInfluenceChain>();double weight=0;int skinGen=0;
            if(e.Skin)
            {
                if(++skins>EndpointSkins||!TrySkinInfluenceChains(id,ref work,EndpointBudget,out var s))return null;
                palette=s.Palette;chains=s.Chains;weight=s.WeightUpper;skinGen=s.RangeGeneration;
                foreach(var c in chains)if(c.Owner!=actor.Value&&c.Owner!=e.Owner)return null;
                matrices=new Matrix4x4[64];
                if(!AlloyRenderer.CopyDbSkinPalette(at,matrices)||!AlloyRenderer.DbBoneEvidenceMatches(at,palette,matrices))return null;
            }
            else if(at>=0)return null;
            if(!MeshArena.HostNumericBounds(e.Range,e.Skin,matrices,SceneDb.PartWorld[p],root.Translation,
                ref work,EndpointBudget,out double radius,out int gen,out var lo,out var hi)||(e.Skin&&gen!=skinGen))return null;
            if(!ActorClearanceReference.Envelope(e.Owner,e.Part,e.Owner==actor.Value?ActorPartRole.Body:ActorPartRole.Attachment,
                lo,hi,out var sphere))return null;
            var role=e.Owner==actor.Value?ChordPartRole.Body:Grafted(new DbId(e.Owner).Index)?ChordPartRole.Graft:ChordPartRole.Rider;
            var m=new EndpointMesh(e,gen,at,palette,matrices,chains,weight,radius,new(sphere,role,new SampleBodyBox(lo,hi,true)));
            if(!MeshCurrent(m))return null;
            meshes[i]=m;max=Math.Max(max,radius);
        }
        // Compare actual columns and effective identity after the read.
        for(int i=0;i<nodes.Length;i++)
            if(!ReadEndpointNode(new DbId(ids[i]),out var again)||again!=nodes[i])return null;
        foreach(var m in meshes)if(!MeshCurrent(m))return null;
        if(stamp!=SceneMutationStamp.Read()||attach!=AttachmentRevision||SceneDb.ObjWorld[actor.Index]!=root)return null;
        return new(root,nodes,meshes,max,work);
    }

    private static bool SameEndpointGeometry(EndpointSample a,EndpointSample b,TemporalPoseStamp pose)
    {
        if(a.Nodes.Length!=b.Nodes.Length||a.Meshes.Length!=b.Meshes.Length)return false;
        for(int i=0;i<a.Nodes.Length;i++)if(a.Nodes[i].Key!=b.Nodes[i].Key||a.Nodes[i].OwnerScale!=b.Nodes[i].OwnerScale)return false;
        for(int i=0;i<a.Meshes.Length;i++)
        {
            var x=a.Meshes[i];var y=b.Meshes[i];
            if(x.Key!=y.Key||x.Generation!=y.Generation||x.BoneBase!=y.BoneBase||!SameChains(x,y))return false;
            if(!x.Key.Skin)continue;
            var s=y.Palette.Pose;
            if(x.Palette.Allocation!=y.Palette.Allocation||y.Palette.Write<=x.Palette.Write||
                s.Owner!=y.Key.Owner||s.Driver!=(y.Key.Owner==pose.Owner?0u:pose.Owner)||s.Scene!=pose.Scene||s.Frame!=pose.Frame||s.Thread!=pose.Thread||
                s.Begin!=pose.Begin||s.Solve<=pose.Begin||s.Solve>=pose.End||s.RunGeneration!=pose.RunGeneration)return false;
        }
        return true;
    }

    internal static PoseEndpointResult ReviewPoseEndpoints(TemporalPoseResult association,TemporalPoseStamp pose,
        out PoseEndpointObservation result,bool forward=false,List<ChordPart>? finalShapes=null)
    {
        result=default;
        if(association!=TemporalPoseResult.OrderedSample||!ExecutedRun(new DbId(pose.Owner),pose,out var run))
            return PoseEndpointResult.TemporalRefused;
        var pair=_endpointPair;
        if(pair==null)return PoseEndpointResult.NotRequested;
        if(pair.Begin.Begin!=pose.Begin||pair.Begin.Owner!=pose.Owner||pair.Begin.Scene!=pose.Scene||
            pair.Begin.Frame!=pose.Frame||pair.Begin.Thread!=pose.Thread)return PoseEndpointResult.TemporalRefused;
        if(pair.Status!=PoseEndpointResult.ObservedEndpoints||pair.Before==null||pair.After==null)return pair.Status;
        if(pair.End!=pose)return PoseEndpointResult.Changed;
        var a=pair.Before;var b=pair.After;
        var current=CaptureEndpoint(new DbId(pose.Scene),new DbId(pose.Owner));
        if(current==null||current.Root!=b.Root||!current.Nodes.AsSpan().SequenceEqual(b.Nodes)||
            current.Meshes.Length!=b.Meshes.Length||current.Radius!=b.Radius)return PoseEndpointResult.Changed;
        for(int i=0;i<b.Meshes.Length;i++)
        {
            var x=b.Meshes[i];var y=current.Meshes[i];
            if(x.Key!=y.Key||x.Generation!=y.Generation||x.BoneBase!=y.BoneBase||x.Radius!=y.Radius||x.Shape!=y.Shape||
                !SamePaletteWrite(x.Palette,y.Palette)||!x.Matrices.AsSpan().SequenceEqual(y.Matrices)||
                !SameChains(x,y))return PoseEndpointResult.Changed;
        }
        if(!ExecutedRun(new DbId(pose.Owner),pose,out var final)||final!=run)return PoseEndpointResult.Changed;
        EndpointForwardObservation bound=default;
        if(forward)TryEndpointForward(pose,run,a,b,out bound);
        if(finalShapes!=null)foreach(var m in b.Meshes)finalShapes.Add(m.Shape);
        result=new(run.Before.Time,run.Posed.Time,a.Meshes.Length,a.Root.Translation,b.Root.Translation,
            a.Radius,b.Radius,a.Work+b.Work+current.Work,bound);
        return PoseEndpointResult.ObservedEndpoints;
    }
}
#endif
