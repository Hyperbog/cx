#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum ActorAttachmentKind { Unknown,DirectBody,ComposedPiece,IndependentAttachment,EffectAttachment }

// Model/node/anchor names are provenance, not verified anatomical regions or
// inventory slots. Each bound is one sampled effective CPU mesh in world axes.
internal readonly record struct ActorCompoundPart(uint Owner,uint Part,ActorAttachmentKind Kind,
    uint Parent,uint Anchor,string? Model,string? Node,string? AnchorName,bool Skin,
    Matrix4x4 World,int Recipe,uint RecipeGeneration,int Range,int RangeGeneration,
    SampleBodyBox Bounds,GeometryGap Gaps);
internal sealed class ActorCompoundSample
{
    private readonly ActorCompoundPart[] _parts;
    internal ReadOnlySpan<ActorCompoundPart> Parts=>_parts;
    internal uint Actor { get; }
    internal Vector3 Root { get; }
    internal int Numeric { get; }
    internal int Direct { get; }
    internal int Composed { get; }
    internal int Independent { get; }
    internal int Effects { get; }
    internal int Unclassified { get; }
    internal int Work { get; }
    internal GeometryGap Gaps { get; }
    private const GeometryGap Unresolved=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private ActorCompoundSample(uint actor,ActorCompoundPart[] parts,Vector3 root,int numeric,int direct,int composed,
        int independent,int effects,int unknown,int work,GeometryGap gaps)
    {
        Actor=actor;_parts=parts;Root=root;Numeric=numeric;Direct=direct;Composed=composed;Independent=independent;
        Effects=effects;Unclassified=unknown;Work=work;Gaps=gaps|Unresolved;
    }
    internal bool Same(ActorCompoundSample other)=>Actor==other.Actor&&Root==other.Root&&Work==other.Work&&
        Gaps==other.Gaps&&Parts.SequenceEqual(other.Parts);
    internal static ActorCompoundSample? Create(uint actor,Vector3 root,ReadOnlySpan<ActorPartEnvelope> expected,
        ReadOnlySpan<ActorCompoundPart> parts,int work,GeometryGap gaps)
    {
        if(actor==0||!FiniteWallFace.Finite(root)||work<0||expected.Length==0||
            parts.Length!=expected.Length||parts.Length>ActorClearanceReference.MaxParts)return null;
        var seen=new HashSet<uint>();int numeric=0,direct=0,composed=0,independent=0,effects=0,unknown=0;
        for(int i=0;i<parts.Length;i++)
        {
            var p=parts[i];var e=expected[i];
            if(p.Owner==0||p.Part==0||p.Owner!=e.Object||p.Part!=e.Part||!seen.Add(p.Part)||
                e.Role!=(p.Owner==actor?ActorPartRole.Body:ActorPartRole.Attachment))return null;
            gaps|=p.Gaps;
            if(p.Bounds.Valid)
            {
                // MeshArena.NewRange starts fresh slots at generation 0.
                // The actual producer verifies HostRangeMatches and recipe
                // identity; the numeric box is never a lease on its own.
                if(!p.Bounds.Supported||p.Recipe<0||p.Range<0||p.RecipeGeneration==0||p.RangeGeneration<0)
                    return null;
                numeric++;
            }
            else gaps|=GeometryGap.DrawBounds;
            if(p.Kind==ActorAttachmentKind.DirectBody&&p.Owner==actor&&p.Parent==0&&p.Anchor==0)direct++;
            else if(p.Owner!=actor&&p.Parent!=0&&p.Anchor!=0&&p.Kind==ActorAttachmentKind.ComposedPiece)composed++;
            else if(p.Owner!=actor&&p.Parent!=0&&p.Anchor!=0&&p.Kind==ActorAttachmentKind.IndependentAttachment)independent++;
            else if(p.Owner!=actor&&p.Parent!=0&&p.Anchor!=0&&p.Kind==ActorAttachmentKind.EffectAttachment)effects++;
            else {unknown++;gaps|=GeometryGap.SceneInventory;}
        }
        return new(actor,parts.ToArray(),root,numeric,direct,composed,independent,effects,unknown,work,gaps);
    }
}
#endif
