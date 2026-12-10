#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal readonly record struct AttachmentDependencyObservation(int Edges,int Owners,
    long Revision,bool DeclaredScaleCandidate);
public static unsafe partial class DbAnim
{
    // Game-thread revision. Global invalidation is deliberately broader
    // than actor ownership, to avoid hiding cross-object mutations.
    private static long _attachmentRevision=1;
    private static readonly long[] _attachmentOwnerRevision=new long[SceneDb.MaxObjects];
    private readonly record struct AttachmentComposeStamp(uint Owner,long Revision,long Frame,
        float Attach,float Scale,bool Opaque,Matrix4x4 World);
    private static readonly AttachmentComposeStamp[] _attachmentCompose=new AttachmentComposeStamp[SceneDb.MaxObjects];
    internal static long AttachmentRevision=>_attachmentRevision;

    internal static void BumpAttachmentRevision(int i)
    {
        if(_attachmentRevision<long.MaxValue)_attachmentRevision++;
        if((uint)i<(uint)_attachmentOwnerRevision.Length)
            _attachmentOwnerRevision[i]=_attachmentRevision;
    }
    private static void NoteAttachmentCompose(int i,float attach,float scale,bool lerping)
    {
        if(!SceneDb.Objects.LiveAt(i)||SceneDb.ObjKindOf[i]!=ObjKind.Model||
            SceneDb.ObjAttachTo[i].IsNull)return;
        _attachmentCompose[i]=new(SceneDb.Objects.IdAt(i).Value,_attachmentRevision,
            RenderSnapshot.FrameSeq,attach,scale,lerping||_vt[i]||
            (!Grafted(i)&&ObjectBridge.ObjectVisualScale!=null),SceneDb.ObjWorld[i]);
    }

    // Observe the actual compose sample, and the nominal visual scale
    // dependency chain (different from the actual graft-owned anchor).
    // The candidate flag is NOT a continuous scale declaration.
    internal static bool TryAttachmentDependencies(DbId actor,CommonAnchorObservation sample,
        ref int work,int budget,out AttachmentDependencyObservation result)
    {
        result=default;
        long revision=AttachmentRevision;
        if(!AttachmentContinuity.Same(revision,revision)||!SceneDb.Objects.Valid(actor)||
            sample.Actor!=actor.Value||sample.Links==null||sample.Links.Length>256)return false;
        int edges=0;bool candidate=true;var owners=new HashSet<uint>();
        foreach(var l in sample.Links)
        {
            if(work>=budget)return false;work++;
            if(l.Kind==CommonAnchorLinkKind.LocalPart)continue;
            edges++;
            var owner=new DbId(l.Owner);var parent=new DbId(l.Parent);var anchor=new DbId(l.Anchor);
            if(!SceneDb.Objects.Valid(owner)||!SceneDb.Objects.Valid(parent)||!SceneDb.Parts.Valid(anchor))return false;
            int i=owner.Index;
            if(SceneDb.ObjAttachTo[i]!=parent||SceneDb.RiderParent(i)!=parent||
                SceneDb.ObjAttachPart[i]!=anchor.Index||SceneDb.ObjAttachMode[i]!=l.Mode||
                l.Mode!=0||_behavior[i]!=0||Grafted(i)!=(l.Kind==CommonAnchorLinkKind.GraftedPiece))return false;
            var composed=_attachmentCompose[i];
            if(composed.Owner!=owner.Value||composed.Revision<_attachmentOwnerRevision[i]||
                composed.Frame!=RenderSnapshot.FrameSeq||composed.World!=SceneDb.ObjWorld[i]||
                !float.IsFinite(composed.Attach)||composed.Attach<=0||
                !float.IsFinite(composed.Scale)||composed.Scale<=0)return false;
            if(composed.Opaque||_vt[i]||_vtLerp[i]||_visScaleRate[i]!=0)candidate=false;
            var cursor=owner;var visited=new HashSet<uint>();
            while(true)
            {
                if(work>=budget||!SceneDb.Objects.Valid(cursor)||!visited.Add(cursor.Value)||
                    SceneDb.ObjScene[cursor.Index]!=SceneDb.ObjScene[actor.Index])return false;
                work++;owners.Add(cursor.Value);
                int j=cursor.Index;
                if(_vt[j]||_vtLerp[j]||_visScaleRate[j]!=0||_behavior[j]!=0||
                    !float.IsFinite(_visScale[j])||_visScale[j]<=0)candidate=false;
                if(cursor==actor)break;
                var up=SceneDb.ObjAttachTo[j];
                if(SceneDb.RiderParent(j)!=up)return false;
                cursor=up;
            }
            // Graft scale depends on animated anchor gain. For independent
            // riders an installed scale callback is opaque even if it
            // returned a constant at this particular compose.
            if(Grafted(i)||ObjectBridge.ObjectVisualScale!=null)candidate=false;
        }
        if(edges==0||!AttachmentContinuity.Same(revision,AttachmentRevision))return false;
        result=new(edges,owners.Count,revision,candidate);return true;
    }
}
#endif
