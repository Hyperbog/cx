#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Alloy.Db;

internal enum CommonAnchorLinkKind { LocalPart, IndependentRider, GraftedPiece }
internal readonly record struct CommonAnchorLink(uint Owner,uint Part,uint Parent,uint Anchor,
    byte Mode,CommonAnchorLinkKind Kind,Matrix4x4 Transform);
internal readonly record struct CommonAnchorObservation(uint Actor,uint Part,Matrix4x4 ActorWorld,
    Matrix4x4 Relative,CommonAnchorLink[] Links);

// Synchronous sampled transform factorization only. No native calls,
// attachment updates, visual callbacks or interval/permission claims.
public static unsafe partial class DbAnim
{
    internal static bool TryCommonAnchor(DbId scene,DbId actor,DbId part,ref int work,int budget,
        out CommonAnchorObservation result,Action? between=null)
    {
        result=default;
        var stamp=(SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,SceneDb.Scenes.MarkClock);
        if(!ReadCommonAnchor(scene,actor,part,ref work,budget,out var a))return false;
        between?.Invoke();
        if(!ReadCommonAnchor(scene,actor,part,ref work,budget,out var b)||
            stamp!=(SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,SceneDb.Scenes.MarkClock)||
            a.ActorWorld!=b.ActorWorld||a.Relative!=b.Relative||
            !a.Links.AsSpan().SequenceEqual(b.Links))return false;
        result=a;return true;
    }

    private static bool ReadCommonAnchor(DbId scene,DbId actor,DbId id,ref int work,int budget,
        out CommonAnchorObservation result)
    {
        result=default;
        if(!SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index]||
            !SceneDb.Objects.Valid(actor)||SceneDb.ObjScene[actor.Index]!=scene||
            !SceneDb.Parts.Valid(id))return false;
        Matrix4x4 actorWorld=SceneDb.ObjWorld[actor.Index],relative=Matrix4x4.Identity;
        if(!SkinAffine(actorWorld)||!Matrix4x4.Invert(actorWorld,out _))return false;
        Matrix4x4 source=SceneDb.PartWorld[id.Index];
        var links=new List<CommonAnchorLink>();
        var seen=new HashSet<uint>();
        var seenOwners=new HashSet<uint>();
        int p=id.Index;
        while(links.Count<256)
        {
            if(work>=budget||!SceneDb.Parts.LiveAt(p))return false;
            work++;
            var part=SceneDb.Parts.IdAt(p);var owner=SceneDb.PartObj[p];
            if(!seen.Add(part.Value)||!SceneDb.Objects.Valid(owner)||
                SceneDb.ObjScene[owner.Index]!=scene)return false;
            int o=owner.Index,first=SceneDb.ObjPartFirst[o],count=SceneDb.ObjPartCount[o];
            if(first<=0||count<=0||p<first||(long)p>=((long)first+count)||
                !SceneDb.PartEnabled[p]||SceneDb.PartMerged[p]||
                SceneDb.ObjLodShown[o]!=0||SceneDb.ObjKindOf[o]!=ObjKind.Model||
                (SceneDb.HitObjClass[o]&HitTest.ClassEffect)!=0)return false;
            var local=Build(SceneDb.PartScale[p],SceneDb.PartRot[p],SceneDb.PartPos[p]);
            int up=SceneDb.PartParent[p];uint parentPart=0;
            Matrix4x4 upper;
            if(up!=-1)
            {
                if(up<first||up>=p||!SceneDb.Parts.LiveAt(up)||SceneDb.PartObj[up]!=owner)return false;
                parentPart=SceneDb.Parts.IdAt(up).Value;upper=SceneDb.PartWorld[up];
            }
            else upper=SceneDb.ObjWorld[o];
            if(!SkinAffine(local)||!SkinAffine(upper)||!SkinAffine(SceneDb.PartWorld[p])||
                local*upper!=SceneDb.PartWorld[p])return false;
            relative*=local;
            links.Add(new(owner.Value,part.Value,parentPart,0,0,CommonAnchorLinkKind.LocalPart,local));
            if(up!=-1){p=up;continue;}
            if(owner==actor)
            {
                if(!SkinAffine(relative)||!NearSample(relative*actorWorld,source))return false;
                result=new(actor.Value,id.Value,actorWorld,relative,links.ToArray());return true;
            }
            if(!seenOwners.Add(owner.Value)||links.Count>=256||work>=budget)return false;
            work++;
            // Only the DB seam's plain placement is in scope. Installed
            // behaviours, offsets, GUI scale and independent orientation
            // remain explicit refusals. No shell pointer is dereferenced.
            byte mode=SceneDb.ObjAttachMode[o];
            if(mode!=0||Behavior(owner)!=0||SceneDb.TextOffsetBehavior[o]!=0||
                SceneDb.TextPosOffset[o]!=Vector3.Zero)return false;
            var nominal=SceneDb.ObjAttachTo[o];
            if(!SceneDb.Objects.Valid(nominal)||nominal==owner||
                SceneDb.ObjScene[nominal.Index]!=scene||SceneDb.RiderParent(o)!=nominal)return false;
            int anchor=SceneDb.ObjAttachPart[o];
            if(anchor<=0||anchor>=SceneDb.Parts.High||!SceneDb.Parts.LiveAt(anchor)||
                string.IsNullOrEmpty(SceneDb.ObjAttachNode[o])||
                SceneDb.NodeNameOf(anchor)!=SceneDb.ObjAttachNode[o])return false;
            var actual=SceneDb.PartObj[anchor];
            // ParentPart accepts anchors owned by a composed descendant.
            // Validate every intervening live edge without calling it (it
            // mutates diagnostics). Reference-node compositions remain out.
            var cursor=actual;var visited=new HashSet<uint>();
            while(cursor!=nominal)
            {
                if(work>=budget||!SceneDb.Objects.Valid(cursor)||cursor==owner||
                    SceneDb.ObjScene[cursor.Index]!=scene||!visited.Add(cursor.Value)||
                    !Grafted(cursor.Index))return false;
                work++;
                var next=SceneDb.ObjAttachTo[cursor.Index];
                if(SceneDb.RiderParent(cursor.Index)!=next)return false;
                cursor=next;
            }
            bool composed=(SceneDb.ObjSeamFlags[o]&(uint)SeamFlag.Composed)!=0;
            bool graft=Grafted(o);
            if(composed&&!graft)return false;
            var aw=SceneDb.PartWorld[anchor];var ow=SceneDb.ObjWorld[o];
            if(!SkinAffine(aw)||!SkinAffine(ow)||!Matrix4x4.Invert(aw,out var inv))return false;
            if(SceneDb.ObjPos[o]!=aw.Translation||SceneDb.ObjRot[o]!=RotOf(aw))return false;
            // Grafts use the anchor world scale. Independent riders use
            // ancestor visual scales; read the composed sample instead of
            // invoking a visual-scale callback or inventing a future value.
            float scale=graft?SceneDb.ObjScale[o]*ScaleOf(aw):ScaleOf(ow);
            if(!float.IsFinite(scale)||scale<=0||
                !NearSample(ow,Build(scale,SceneDb.ObjRot[o],SceneDb.ObjPos[o])))return false;
            var edge=ow*inv;
            if(!SkinAffine(edge)||!NearSample(edge*aw,ow))return false;
            relative*=edge;
            links.Add(new(owner.Value,0,nominal.Value,SceneDb.Parts.IdAt(anchor).Value,mode,
                graft?CommonAnchorLinkKind.GraftedPiece:CommonAnchorLinkKind.IndependentRider,edge));
            p=anchor;
        }
        return false;
    }

    // Tolerance detects gross sample disagreement, not numerical error
    // bounds. Exact local recomposition and repeat capture are separate gates.
    private static bool NearSample(Matrix4x4 a,Matrix4x4 b)
    {
        if(!SkinAffine(a)||!SkinAffine(b))return false;
        static bool Near(float x,float y)=>Math.Abs((double)x-y)<=.002+1e-6*Math.Max(Math.Abs(x),Math.Abs(y));
        return Near(a.M11,b.M11)&&Near(a.M12,b.M12)&&Near(a.M13,b.M13)&&
            Near(a.M21,b.M21)&&Near(a.M22,b.M22)&&Near(a.M23,b.M23)&&
            Near(a.M31,b.M31)&&Near(a.M32,b.M32)&&Near(a.M33,b.M33)&&
            Near(a.M41,b.M41)&&Near(a.M42,b.M42)&&Near(a.M43,b.M43);
    }
}
#endif
