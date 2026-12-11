#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal readonly record struct ExecutedRigidRange(RigidRangeObservation Mesh,float From,float To,double Radius);
public static unsafe partial class DbAnim
{
    private readonly record struct RigidLocal(uint Part,uint Parent,int Node,Vector3 Pos,Quaternion Rot,float Scale);
    private sealed record RigidRider(uint Owner,uint Anchor,ModelDef Model,long Run,long Writer,
        float Scale,RigidLocal[] Locals);
    private sealed record RigidRiderStart(uint Owner,long Token,float Scale,float Visual,RigidRider[] Riders);
    private static readonly RigidRiderStart?[] _rigidRiderStart=new RigidRiderStart?[SceneDb.MaxObjects];
    private static readonly long[] _rigidWriter=new long[SceneDb.MaxObjects];
    private static void BumpRigidWriter(int i)
    {
        if(_rigidWriter[i]<long.MaxValue)_rigidWriter[i]++;
    }
    // Direct independent riders only. No graft animation, nested riders,
    // native scale provider, morph, procedural pose or local run assumed.
    private static bool ReadRigidRider(DbId actor,DbId owner,ref int remaining,out RigidRider? result)
    {
        result=null;
        if(!SceneDb.Objects.Valid(owner)||owner==actor)return false;
        int i=owner.Index,a=actor.Index,p=SceneDb.ObjAttachPart[i];
        var m=SceneDb.ObjModel[i];int first=SceneDb.ObjPartFirst[i],n=SceneDb.ObjPartCount[i];
        if(SceneDb.ObjKindOf[i]!=ObjKind.Model||SceneDb.ObjScene[i]!=SceneDb.ObjScene[a]||
            SceneDb.ObjAttachTo[i]!=actor||SceneDb.RiderParent(i)!=actor||Grafted(i)||
            (SceneDb.ObjSeamFlags[i]&(uint)SeamFlag.Composed)!=0||
            SceneDb.ObjAttachMode[i]!=0||SceneDb.TextOffsetBehavior[i]!=0||SceneDb.TextPosOffset[i]!=Vector3.Zero||
            p<=0||!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=actor||
            _runN[i]!=0||_behavior[i]!=0||_lookAt[i].Active||_vt[i]||_vtLerp[i]||
            _visScaleRate[i]!=0||_speedRate[i]!=0||_hasDangly[i]||_hasSkin[i]||
            (_flags[i]&ObjAnim.Sync)!=0||SceneDb.ObjLodShown[i]!=0||
            m==null||m.Refusals!=0||first<=0||n<=0||n>remaining||(long)first+n>SceneDb.Parts.High||
            !float.IsFinite(SceneDb.ObjScale[i])||SceneDb.ObjScale[i]<=0||
            _runGeneration[i]==long.MaxValue||_rigidWriter[i]==long.MaxValue)return false;
        remaining-=n;
        var locals=new RigidLocal[n];
        for(int k=0;k<n;k++)
        {
            int q=first+k,node=SceneDb.PartNode[q],parent=SceneDb.PartParent[q];
            if(!SceneDb.Parts.LiveAt(q)||SceneDb.PartObj[q]!=owner||!ReferenceEquals(SceneDb.PartModel[q],m)||
                (uint)node>=(uint)m.Nodes.Length||m.Nodes[node].Kind is not (NodeKind.Dummy or NodeKind.TriMesh)||
                m.Nodes[node].Skin!=null||SceneDb.PartMerged[q]||!SceneDb.PartEnabled[q]||
                (parent!=-1&&(parent<first||parent>=q)))return false;
            locals[k]=new(SceneDb.Parts.IdAt(q).Value,parent<0?0:SceneDb.Parts.IdAt(parent).Value,
                node,SceneDb.PartPos[q],SceneDb.PartRot[q],SceneDb.PartScale[q]);
        }
        result=new(owner.Value,SceneDb.Parts.IdAt(p).Value,m,_runGeneration[i],_rigidWriter[i],SceneDb.ObjScale[i],locals);
        return true;
    }
    private static void BeginRigidRiders(DbId actor,long token)
    {
        int a=actor.Index;_rigidRiderStart[a]=null;
        // No work beyond this branch for actors with no riders.
        if(SceneDb.FirstRider(a)==0||ObjectBridge.ObjectVisualScale!=null||
            !SceneDb.ObjAttachTo[a].IsNull)return;
        int remaining=128,hops=0;
        var riders=new List<RigidRider>();
        for(int k=SceneDb.FirstRider(a);k!=0;k=SceneDb.NextRider(k-1))
        {
            if(++hops>16||remaining<=0)return;
            int i=k-1;
            if(SceneDb.Objects.LiveAt(i)&&ReadRigidRider(actor,SceneDb.Objects.IdAt(i),ref remaining,out var r))
                riders.Add(r!);
        }
        _rigidRiderStart[a]=new(actor.Value,token,SceneDb.ObjScale[a],_visScale[a],riders.ToArray());
    }
    private static bool ConstantLocal(RigidLocal l,uint owner,out PoseRangeLink range)
    {
        range=default;
        double t=Math.BitIncrement(Math.BitIncrement(Math.Abs((double)l.Pos.X)+Math.Abs((double)l.Pos.Y))+Math.Abs((double)l.Pos.Z));
        double q=Math.BitIncrement(Math.BitIncrement(Math.BitIncrement((double)l.Rot.X*l.Rot.X+(double)l.Rot.Y*l.Rot.Y)+(double)l.Rot.Z*l.Rot.Z)+(double)l.Rot.W*l.Rot.W);
        if(!double.IsFinite(q)||q<.25||q>4||!float.IsFinite(l.Scale))return false;
        double g=Math.BitIncrement(Math.Max(1,Math.BitIncrement(2*q-1))*Math.Abs((double)l.Scale));
        if(!AnimationTrackRange.Compose(new(0,1),new(t,g),out var b))return false;
        range=new(owner,l.Part,l.Parent,0,b);return true;
    }

    // World-axis radius about actor origin under ideal root rotation.
    // Not a trajectory or actual previous-pose certificate.
    internal static bool TryExecutedRigidRange(TemporalPoseResult association,TemporalPoseStamp pose,DbId part,
        ref int work,int budget,out ExecutedRigidRange result)
    {
        result=default;
        if(association!=TemporalPoseResult.OrderedSample||!SceneDb.Parts.Valid(part))return false;
        var actor=new DbId(pose.Owner);var scene=new DbId(pose.Scene);
        if(!TryExecutedAnimationHierarchy(actor,pose,ref work,budget,out var tree)||
            !SceneDb.ObjAttachTo[actor.Index].IsNull||
            !TryRigidLocalRadius(part,ref work,budget,out var mesh)||
            !TryCommonAnchor(scene,actor,part,ref work,budget,out var anchor))return false;
        int a=actor.Index;
        // Restrict root to unit object scale; actual orientation rounding and
        // previous pose/trajectory qualification are deferred.
        if(SceneDb.ObjScale[a]!=1f||_vt[a]||_vtLerp[a])return false;
        var locals=new Dictionary<uint,PoseRangeLink>();
        foreach(var l in tree.Links)if(!locals.TryAdd(l.Part,l))return false;
        var edges=new Dictionary<uint,DeclaredAttachmentRange>();
        var owner=SceneDb.PartObj[part.Index];
        if(owner!=actor)
        {
            var start=_rigidRiderStart[a];
            if(start==null||start.Owner!=actor.Value||start.Token!=pose.Begin||
                start.Scale!=1||start.Visual!=_visScale[a]||ObjectBridge.ObjectVisualScale!=null||
                !float.IsFinite(start.Visual)||start.Visual<=0||
                !TryAttachmentDependencies(actor,anchor,ref work,budget,out var deps)||
                !deps.DeclaredScaleCandidate||deps.Edges!=1)return false;
            RigidRider? prior=null;
            foreach(var r in start.Riders)if(r.Owner==owner.Value){prior=r;break;}
            int remaining=Math.Min(128,budget-work);
            if(prior==null||!ReadRigidRider(actor,owner,ref remaining,out var now)||now==null||
                prior.Owner!=now.Owner||prior.Anchor!=now.Anchor||!ReferenceEquals(prior.Model,now.Model)||
                prior.Run!=now.Run||prior.Writer!=now.Writer||prior.Scale!=now.Scale||
                !prior.Locals.AsSpan().SequenceEqual(now.Locals))return false;
            foreach(var l in now.Locals)
            {
                if(work>=budget)return false;work++;
                if(!ConstantLocal(l,owner.Value,out var b)||!locals.TryAdd(l.Part,b))return false;
            }
            // Independent attachment discards anchor scale. Its absolute
            // gain is own object scale times the nominal parent's visual
            // scale, with an ideal normalized orientation.
            double gain=Math.BitIncrement((double)now.Scale*start.Visual);
            edges.Add(owner.Value,new(owner.Value,actor.Value,now.Anchor,0,false,gain));
        }
        if(!TryDeclaredAnchorRadius(actor,anchor,mesh.Radius,1,locals,edges,
            ref work,budget,out double radius)||
            !TryRigidLocalRadius(part,ref work,budget,out var current)||current!=mesh||
            !ExecutedRun(actor,pose,out _))return false;
        result=new(mesh,tree.From,tree.To,radius);return true;
    }
}
#endif
