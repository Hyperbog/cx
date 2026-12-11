#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal readonly record struct EndpointForwardObservation(int RigidParts,double RigidRadius,
    int GraftRigidParts,int GraftSkinParts,int CrossInfluences,double GraftIdealRadius,int Work);
public static unsafe partial class DbAnim
{
    private readonly record struct EndpointGraft(uint Driver,uint Owner,long Token,ModelCache.AnimBinding Binding,
        int Under,float Time,float Scale,float Weight);
    [ThreadStatic] private static List<EndpointGraft>? _endpointGrafts;
    private static bool EndpointPlainGraft(DbId actor,DbId owner)
    {
        if(!SceneDb.Objects.Valid(actor)||!SceneDb.Objects.Valid(owner)||actor==owner)return false;
        int o=owner.Index,p=SceneDb.ObjAttachPart[o];
        return Grafted(o)&&SceneDb.ObjSeamAppendOwner[o]==actor&&SceneDb.ObjSeamAppendHead[o].IsNull&&
            SceneDb.ObjAttachTo[o]==actor&&SceneDb.RiderParent(o)==actor&&
            SceneDb.ObjScene[o]==SceneDb.ObjScene[actor.Index]&&SceneDb.FirstRider(o)==0&&
            p>0&&SceneDb.Parts.LiveAt(p)&&SceneDb.PartObj[p]==actor&&
            SceneDb.ObjAttachMode[o]==0&&SceneDb.TextOffsetBehavior[o]==0&&SceneDb.TextPosOffset[o]==Vector3.Zero&&
            _runN[o]==0&&_behavior[o]==0&&!_lookAt[o].Active&&!_vt[o]&&!_vtLerp[o]&&
            !_hasDangly[o]&&_speedRate[o]==0&&_visScaleRate[o]==0&&(_flags[o]&ObjAnim.Sync)==0&&
            SceneDb.ObjLodShown[o]==0&&float.IsFinite(SceneDb.ObjScale[o])&&SceneDb.ObjScale[o]>0;
    }
    private static void NoteEndpointGraft(DbId driver,DbId owner,ModelCache.AnimBinding binding,int under,float time,float scale,float weight)
    {
        var pair=_endpointPair;var list=_endpointGrafts;
        if(pair==null||list==null||pair.Begin.Owner!=driver.Value||pair.End.Begin!=0||
            pair.Begin.Begin!=_temporalPose[driver.Index].Begin||!EndpointPlainGraft(driver,owner))return;
        if(list.Count>=16){_endpointGrafts=null;return;}
        list.Add(new(driver.Value,owner.Value,pair.Begin.Begin,binding,under,time,scale,weight));
    }
    private static bool HasEndpointGraft(DbId driver,DbId owner,long token)
        =>FindEndpointGraft(driver,owner,token,out _);
    private static bool FindEndpointGraft(DbId driver,DbId owner,long token,out EndpointGraft result)
    {
        result=default;bool found=false;
        if(_endpointGrafts==null||!EndpointPlainGraft(driver,owner))return false;
        foreach(var g in _endpointGrafts)
        {
            if(g.Driver!=driver.Value||g.Owner!=owner.Value||g.Token!=token)continue;
            if(found||g.Weight!=1f)return false;result=g;found=true;
        }
        return found;
    }
    private static bool IdentityRotation(Quaternion q)=>q.X==0&&q.Y==0&&q.Z==0&&Math.Abs(q.W)==1;
    private static double L1(Vector3 v)=>Math.BitIncrement(Math.BitIncrement(Math.Abs((double)v.X)+Math.Abs((double)v.Y))+Math.Abs((double)v.Z));

    // Conditional evaluation from the captured old columns for every
    // supported time parameter, plus the actual old columns. No claim
    // the engine executes all those intermediate poses. Single-key
    // quaternion sampling invokes the real full-weight Slerp once,
    // including its return-old escape. Changing keys use a separate
    // conditional trig bound, never an ideal unit-quaternion assumption.
    private static bool EndpointLocal(EndpointNode a,EndpointNode b,ControllerTrack[] tracks,
        TemporalRun run,ref int work,int budget,out AnimationLinkRange bound,out bool idealGraft)
    {
        bound=default;idealGraft=false;
        double t=Math.Max(L1(a.Pos),L1(b.Pos)),scale=Math.Max(Math.Abs((double)a.Scale),Math.Abs((double)b.Scale));
        Quaternion q=a.Rot;int seen=0;double varyingGain=0;
        idealGraft=IdentityRotation(a.Rot)&&IdentityRotation(b.Rot)&&a.Scale>0&&b.Scale>0;
        foreach(var c in tracks)
        {
            if(work>=budget)return false;work++;
            int bit=c.Type==CtlPosition?1:c.Type==CtlOrientation?2:c.Type==CtlScale?4:0;
            if(bit==0||(seen&bit)!=0)return false;seen|=bit;
            if(bit==2)
            {
                if(c.Bezier||c.Columns!=4||(run.Curves&&c.Times.Length>=3))return false;
                if(c.Times.Length==1)
                {
                    if(!AnimationTrackRange.RotationGain(c.Times,c.Values,ref work,budget,out _))return false;
                    q=Slerp(a.Rot,Q4(c.Values,0),1f);
                    idealGraft&=IdentityRotation(q)&&IdentityRotation(Q4(c.Values,0));
                }
                else
                {
                    if(!ConditionalTurnRange.Gain(c.Times,c.Values,a.Rot,ref work,budget,out varyingGain))return false;
                    q=Slerp(a.Rot,SampleQuat(c,run.Posed.Time),1f);
                    idealGraft=false;
                }
                if(q!=b.Rot)return false;
            }
            else
            {
                int width=bit==1?3:1;
                if(c.Columns!=width||(bit==1&&run.Curves&&!c.Bezier&&c.Times.Length>=3)||
                    !FloatContainment.TrackMagnitude(c.Times,c.Values,width,c.Bezier,run.Before.Time,run.Posed.Time,
                        bit==1?run.Posed.PositionScale:1f,ref work,budget,out double h))return false;
                if(bit==1)t=Math.Max(t,h);
                else
                {
                    scale=Math.Max(scale,h);
                    idealGraft&=c.Times.Length==1&&!c.Bezier&&c.Values[0]>0;
                }
            }
        }
        if(((seen&1)==0&&a.Pos!=b.Pos)||((seen&2)==0&&a.Rot!=b.Rot)||((seen&4)==0&&a.Scale!=b.Scale))return false;
        if(!FloatContainment.AffineMagnitude(Matrix4x4.CreateFromQuaternion(a.Rot),out var r0)||
            !FloatContainment.AffineMagnitude(Matrix4x4.CreateFromQuaternion(q),out var r1)||
            !FloatContainment.RoundedCompose(new(0,Math.Max(varyingGain,Math.Max(r0.Gain,r1.Gain))),new(0,scale),out var g))return false;
        return AnimationTrackRange.Compose(new(0,1),new(t,g.Gain),out bound);
    }

    private static bool TryEndpointForward(TemporalPoseStamp pose,TemporalRun run,EndpointSample before,
        EndpointSample after,out EndpointForwardObservation result)
    {
        result=default;const int budget=262144;int work=0,rigidCount=0,graftRigid=0,graftSkin=0,cross=0;
        double rigidRadius=0,graftRadius=0;var actor=new DbId(pose.Owner);var scene=new DbId(pose.Scene);
        if(before.Root!=after.Root||!FloatContainment.AffineMagnitude(before.Root,out var root))return false;
        var ranges=new Dictionary<uint,PoseRangeLink>();var worlds=new Dictionary<uint,AnimationLinkRange>();
        var edges=new Dictionary<uint,DeclaredAttachmentRange>();
        bool graftIdeal=before.Root==Matrix4x4.Identity;
        for(int i=0;i<before.Nodes.Length;i++)
        {
            if(work>=budget)return false;work++;
            var a=before.Nodes[i];var b=after.Nodes[i];var k=a.Key;
            // Independent riders have their own prior range observer;
            // this new forward numeric subset never certifies them.
            if(k.Owner!=pose.Owner&&!k.Graft)continue;
            var binding=run.Binding!;
            if(k.Graft)
            {
                var owner=new DbId(k.Owner);
                if(!FindEndpointGraft(actor,owner,pose.Begin,out var g)||g.Time!=run.Posed.Time||
                    g.Scale!=run.Posed.PositionScale||!ReferenceEquals(g.Binding.Model,k.Model)||
                    !ReferenceEquals(g.Binding,ModelCache.BindUnder(k.Model,run.Clip!,g.Under))||
                    AnchorChild(run.Model!,Inverse(run.Binding!),run.Clip!,new DbId(k.Anchor).Index,k.Model)!=g.Under)return false;
                binding=g.Binding;
                if(k.Parent==0&&!edges.TryAdd(k.Owner,new(k.Owner,pose.Owner,k.Anchor,0,true,a.OwnerScale)))return false;
            }
            int[] inv=Inverse(binding);
            if((uint)k.Node>=(uint)inv.Length)return false;
            int an=inv[k.Node];ControllerTrack[] tracks=Array.Empty<ControllerTrack>();
            if(an>=0)
            {
                if((uint)an>=(uint)run.Clip!.Nodes.Length||run.Clip.Nodes[an].AnimMesh!=null)return false;
                tracks=run.Clip.Nodes[an].Controllers;
            }
            if(!EndpointLocal(a,b,tracks,run,ref work,budget,out var local,out bool ideal))return false;
            graftIdeal&=ideal;
            if(!ranges.TryAdd(k.Part,new(k.Owner,k.Part,k.Parent,0,local)))return false;
            if(!k.Graft)
            {
                var up=root;
                if(k.Parent!=0&&!worlds.TryGetValue(k.Parent,out up))return false;
                if(!FloatContainment.RoundedCompose(up,local,out var world)||!worlds.TryAdd(k.Part,world))return false;
            }
        }
        foreach(var mesh in after.Meshes)
        {
            var id=new DbId(mesh.Key.Part);var owner=new DbId(mesh.Key.Owner);
            if(owner==actor&&!mesh.Key.Skin)
            {
                if(!worlds.TryGetValue(id.Value,out var world)||!TryRigidLocalRadius(id,ref work,budget,out var m)||
                    m.RangeGeneration!=mesh.Generation||m.RecipeGeneration!=mesh.Key.Generation||
                    !FloatContainment.RoundedRadius(world,m.Radius,before.Root.Translation,out double r))return false;
                rigidCount++;rigidRadius=Math.Max(rigidRadius,r);
            }
            else if(owner!=actor&&edges.ContainsKey(owner.Value))
            {
                // Exact identity rotations and positive scales only:
                // graft's ideal anchor scale is then a uniform gain.
                // This is NOT a float proof of ScaleOf/RotOf or inverse.
                if(!graftIdeal)return false;
                double radius;
                if(mesh.Key.Skin)
                {
                    var radii=new double[mesh.Chains.Length];
                    for(int j=0;j<radii.Length;j++)
                    {
                        var c=mesh.Chains[j];
                        if(!TryCommonAnchor(scene,actor,new DbId(c.Parts[0]),ref work,budget,out var anchor)||
                            !TryDeclaredCrossInfluence(actor,c,anchor,1,ranges,edges,ref work,budget,out radii[j]))return false;
                        if(c.Owner!=owner.Value)cross++;
                    }
                    if(!PosedIntervalReference.WeightedRadius(radii,mesh.WeightUpper,0,out radius))return false;
                    graftSkin++;
                }
                else
                {
                    if(!TryRigidLocalRadius(id,ref work,budget,out var m)||m.RangeGeneration!=mesh.Generation||
                        !TryCommonAnchor(scene,actor,id,ref work,budget,out var anchor)||
                        !TryDeclaredAnchorRadius(actor,anchor,m.Radius,1,ranges,edges,ref work,budget,out radius))return false;
                    graftRigid++;
                }
                graftRadius=Math.Max(graftRadius,radius);
            }
        }
        if(!ExecutedRun(actor,pose,out var current)||current!=run)return false;
        foreach(var m in after.Meshes)if(!MeshCurrent(m))return false;
        result=new(rigidCount,rigidRadius,graftRigid,graftSkin,cross,graftRadius,work);
        return rigidCount+graftRigid+graftSkin>0;
    }
}
#endif
