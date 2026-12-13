#if CX_CONTACT_CAPTURE
using System;
using CX.Alloy.Mdl;
using CX.Services.Anim;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal readonly record struct AnimationHierarchyObservation(string Clip,float From,float To,int Parts,
    int MissingChannels,double MaxTranslation,double MaxGain,int Work,PoseRangeLink[] Links);

internal readonly record struct ExecutedEyeAnchorRange(TemporalPoseStamp Pose,uint Part,
    float From,float To,double ModelLocalRadius,int MissingChannels);

// Cold, game-thread observation of actual DB animation binding and run state.
// Bounds are local to this object's root, not an actor/world interval.
public static unsafe partial class DbAnim
{
    internal static bool TryAnimationHierarchy(DbId obj,ref int work,int budget,out AnimationHierarchyObservation result)
        =>TryAnimationHierarchyCore(obj,null,ref work,budget,out result);

    internal static bool TryExecutedAnimationHierarchy(DbId obj,TemporalPoseStamp pose,
        ref int work,int budget,out AnimationHierarchyObservation result)
        =>TryAnimationHierarchyCore(obj,pose,ref work,budget,out result);

    // Actual executed binding pivot chain, not a mesh or assumed head.
    // Retrospective only: old pre-step locals and future transitions
    // are NOT attested. Direct owner only, missing channels reported.
    internal static bool TryExecutedEyeAnchorRange(DbId actor,DbId part,TemporalPoseStamp pose,
        ref int work,int budget,out ExecutedEyeAnchorRange range)
    {
        range=default;
        if(!SceneDb.Parts.Valid(part)||SceneDb.PartObj[part.Index]!=actor||
            !TryExecutedAnimationHierarchy(actor,pose,ref work,budget,out var tree))return false;
        uint next=part.Value;double radius=0;int missing=0,depth=0;
        while(next!=0)
        {
            if(++depth>64)return false;
            bool found=false;
            foreach(var link in tree.Links)
            {
                if(work>=budget)return false;work++;
                if(link.Part!=next)continue;
                if(link.Owner!=actor.Value||!AnimationTrackRange.Radius(link.Range,radius,out double upper))return false;
                radius=upper;missing+=link.Missing;next=link.Parent;found=true;break;
            }
            if(!found)return false;
        }
        if(!ExecutedRun(actor,pose,out _))return false;
        range=new(pose,part.Value,tree.From,tree.To,radius,missing);return true;
    }

    private static bool TryAnimationHierarchyCore(DbId obj,TemporalPoseStamp? pose,
        ref int work,int budget,out AnimationHierarchyObservation result)
    {
        result=default;
        if(!SceneDb.Objects.Valid(obj))return false;
        TemporalRun executed=default;
        if(pose is { } expected&&!ExecutedRun(obj,expected,out executed))return false;
        int o=obj.Index,first=SceneDb.ObjPartFirst[o],count=SceneDb.ObjPartCount[o];
        if(_runN[o]!=1||_block[o]<0||_block[o]>=MaxBlocks||first<=0||count<=0||
            count>ActorClearanceReference.MaxParts||(long)first+count>SceneDb.Parts.High||
            SceneDb.ObjLodShown[o]!=0)return false;
        int s=Slot(o,0),flags=_rFlags[s];
        var anim=_rAnim[s];var model=SceneDb.ObjModel[o];
        float from=_rPrev[s],to=_rTime[s],scale=_rPosScale[s];
        if(anim==null||model==null||model.Refusals!=0||!float.IsFinite(anim.Length)||anim.Length<0||
            (flags&(RunFlags.FadeOut|RunFlags.Queued|RunFlags.AddIn))!=0||
            Weight(o,_rBlend[s])!=1f||!float.IsFinite(_rRate[s])||_rRate[s]<0||
            !float.IsFinite(from)||!float.IsFinite(to)||from<0||from>to||to>anim.Length||
            !float.IsFinite(scale)||model.Nodes.Length>4096||anim.Nodes.Length>4096)return false;
        if(pose.HasValue)
        {
            from=executed.Before.Time;to=executed.Posed.Time;scale=executed.Posed.PositionScale;
        }
        var bind=pose.HasValue?executed.Binding!:ModelCache.Bind(model,anim);
        if(bind.Bound==0)return false;
        int[] inv=Inverse(bind);
        Span<AnimationLinkRange> chains=stackalloc AnimationLinkRange[count];
        var links=new PoseRangeLink[count];
        int missing=0;double maxT=0,maxG=0;int initial=work;
        for(int k=0;k<count;k++)
        {
            if(work>=budget)return false;work++;
            int p=first+k,node=SceneDb.PartNode[p],parent=SceneDb.PartParent[p];
            if(!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=obj||!ReferenceEquals(SceneDb.PartModel[p],model)||
                SceneDb.PartMerged[p]||(uint)node>=(uint)inv.Length||
                (parent!=-1&&(parent<first||parent>=p)))return false;
            int a=inv[node];
            var pos=SceneDb.PartPos[p];var rot=SceneDb.PartRot[p];float sc=SceneDb.PartScale[p];
            double translation=Math.Abs((double)pos.X)+Math.Abs((double)pos.Y)+Math.Abs((double)pos.Z);
            double magnitude=Math.Abs((double)sc),q=(double)rot.X*rot.X+(double)rot.Y*rot.Y+(double)rot.Z*rot.Z+(double)rot.W*rot.W;
            if(!double.IsFinite(q)||q<.25||q>4)return false;
            double gain=Math.Max(1,2*q-1);
            int seen=0;
            if(a>=0)
            {
                if((uint)a>=(uint)anim.Nodes.Length||anim.Nodes[a].AnimMesh!=null)return false;
                foreach(var c in anim.Nodes[a].Controllers)
                {
                    if(work>=budget)return false;work++;
                    int bit=c.Type==CtlPosition?1:c.Type==CtlOrientation?2:c.Type==CtlScale?4:0;
                    if(bit==0)
                    {
                        // A non-transform controller can dispatch an opaque
                        // channel callback. Strict executed range refuses it.
                        if(pose.HasValue)return false;
                        continue;
                    }
                    if((seen&bit)!=0)return false;seen|=bit;
                    double r;
                    if(bit==2)
                    {
                        if(c.Columns!=4||c.Bezier||(AnimKnobs.Curves.V&&c.Times.Length>=3)||
                            !AnimationTrackRange.RotationGain(c.Times,c.Values,ref work,budget,out r))return false;
                        gain=Math.Max(gain,r);
                    }
                    else
                    {
                        int width=bit==1?3:1;
                        if(pose.HasValue&&bit==1&&!c.Bezier&&c.Times.Length>=3&&executed.Curves)return false;
                        if(c.Columns!=width||!AnimationTrackRange.Magnitude(c.Times,c.Values,width,c.Bezier,
                            from,to,bit==1?scale:1f,ref work,budget,out r))return false;
                        if(bit==1)translation=Math.Max(translation,r);else magnitude=Math.Max(magnitude,r);
                    }
                }
            }
            // A missing channel is a sampled value only; other writers may
            // change it. Record this gap rather than infer a constant track.
            int absent=3-System.Numerics.BitOperations.PopCount((uint)seen);
            missing+=absent;
            var local=new AnimationLinkRange(translation,Math.BitIncrement(gain*magnitude));
            links[k]=new(obj.Value,SceneDb.Parts.IdAt(p).Value,
                parent==-1?0u:SceneDb.Parts.IdAt(parent).Value,absent,local);
            var up=parent==-1?new AnimationLinkRange(0,1):chains[parent-first];
            if(!AnimationTrackRange.Compose(up,local,out chains[k]))return false;
            maxT=Math.Max(maxT,chains[k].Translation);maxG=Math.Max(maxG,chains[k].Gain);
        }
        if(pose is { } final&&(!ExecutedRun(obj,final,out var current)||current!=executed))return false;
        result=new(anim.Name,from,to,count,missing,maxT,maxG,work-initial,links);
        return true;
    }
}
#endif
