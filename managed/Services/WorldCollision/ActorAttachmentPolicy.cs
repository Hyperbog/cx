#if CX_CONTACT_CAPTURE
using CX.Alloy.Db;

namespace CX.Services.WorldCollision;

internal enum ActorAttachmentKind { Unknown,DirectBody,ComposedPiece,IndependentAttachment,EffectAttachment }
internal readonly record struct ActorAttachmentEvidence(DbId Object,DbId Parent,DbId Anchor,
    string? AnchorName,ActorAttachmentKind Kind);

// Attachment topology is evidence, NOT an inventory-slot mapping or a
// physical-solid flag. Never infer weapon/shield/helmet from a node name.
internal static class ActorAttachmentPolicy
{
    internal static ActorAttachmentEvidence Observe(DbId scene,DbId actor,DbId obj)
    {
        if(!SceneDb.Objects.Valid(obj)||!SceneDb.Objects.Valid(actor)||
            SceneDb.ObjScene[obj.Index]!=scene||SceneDb.ObjScene[actor.Index]!=scene)return default;
        if(obj==actor)return new(obj,default,default,null,ActorAttachmentKind.DirectBody);
        DbId parent=SceneDb.ObjAttachTo[obj.Index],anchor=default;
        string? name=SceneDb.ObjAttachNode[obj.Index];
        ActorAttachmentEvidence Unknown()=>new(obj,parent,anchor,name,ActorAttachmentKind.Unknown);
        int p=SceneDb.ObjAttachPart[obj.Index];
        if(!SceneDb.Objects.Valid(parent)||SceneDb.RiderParent(obj.Index)!=parent||
            p<=0||p>=SceneDb.Parts.High||!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=parent||
            string.IsNullOrEmpty(name)||SceneDb.NodeNameOf(p)!=name)return Unknown();
        anchor=SceneDb.Parts.IdAt(p);
        bool composed=(SceneDb.ObjSeamFlags[obj.Index]&(uint)SeamFlag.Composed)!=0;
        bool effect=(SceneDb.HitObjClass[obj.Index]&HitTest.ClassEffect)!=0;
        if(effect&&composed)return Unknown();
        DbId cursor=parent;
        for(int depth=0;depth<64;depth++)
        {
            if(!SceneDb.Objects.Valid(cursor)||SceneDb.ObjScene[cursor.Index]!=scene)return Unknown();
            if(cursor==actor)return new(obj,parent,anchor,name,effect?ActorAttachmentKind.EffectAttachment:
                composed?ActorAttachmentKind.ComposedPiece:ActorAttachmentKind.IndependentAttachment);
            DbId next=SceneDb.ObjAttachTo[cursor.Index];
            if(next.IsNull||next==cursor||SceneDb.RiderParent(cursor.Index)!=next)return Unknown();
            cursor=next;
        }
        return Unknown();
    }
}
#endif
