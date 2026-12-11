#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal enum UnifiedEnvelopeResult { TemporalRefused,InventoryRefused,RangeRefused,Changed,ObservedInventory }
internal readonly record struct UnifiedEnvelope(float From,float To,int SkinParts,int RigidParts,double Radius,
    bool NumericSample=false,double SampleRadius=0);
public static unsafe partial class DbAnim
{
    private readonly record struct EnvelopeRoot(uint Owner,long Token,float Scale,long Writer);
    private static readonly EnvelopeRoot[] _envelopeRoot=new EnvelopeRoot[SceneDb.MaxObjects];
    private readonly record struct EnvelopePart(uint Owner,uint Part,bool Skin,int Recipe,uint Generation,int Range);
    // Enumerate the observed DB inventory independently of the successful
    // envelopes. Reject unsupported owner topology and node kinds rather
    // than infer that an omitted mesh is harmless. Cold bounded scan only.
    private static bool EnvelopeInventory(DbId scene,DbId actor,ref int work,int budget,
        out List<EnvelopePart> expected,List<uint>? nodesOut=null,bool allowGrafts=false)
    {
        expected=new();
        var owners=new HashSet<uint>{actor.Value};
        int a=actor.Index;
        for(int k=SceneDb.FirstRider(a);k!=0;k=SceneDb.NextRider(k-1))
        {
            if(work>=budget)return false;work++;
            int i=k-1;
            if(!SceneDb.Objects.LiveAt(i)||SceneDb.RiderParent(i)!=actor||
                SceneDb.ObjAttachTo[i]!=actor||SceneDb.ObjScene[i]!=scene||
                SceneDb.FirstRider(i)!=0||SceneDb.ObjKindOf[i]!=ObjKind.Model||
                ((SceneDb.ObjSeamFlags[i]&(uint)SeamFlag.Composed)!=0&&(!allowGrafts||!EndpointPlainGraft(actor,SceneDb.Objects.IdAt(i))))||
                (SceneDb.HitObjClass[i]&HitTest.ClassEffect)!=0||
                !owners.Add(SceneDb.Objects.IdAt(i).Value)||owners.Count>17)return false;
        }
        if(allowGrafts)
        {
            var pieces=new HashSet<uint>();
            for(var c=SceneDb.ObjSeamAppendHead[a];!c.IsNull;c=SceneDb.ObjSeamAppendNext[c.Index])
            {
                if(work>=budget)return false;work++;
                if(!SceneDb.Objects.Valid(c)||!owners.Contains(c.Value)||!pieces.Add(c.Value)||
                    pieces.Count>16||!EndpointPlainGraft(actor,c))return false;
            }
            foreach(uint o in owners)
                if(o!=actor.Value&&Grafted(new DbId(o).Index)!=pieces.Contains(o))return false;
        }
        // Cross-check nominal/reverse links, including cross-scene and
        // nested ownership even if the ordinary capture omitted them.
        for(int o=1;o<SceneDb.Objects.High;o++)
        {
            if(work>=budget)return false;work++;
            if(!SceneDb.Objects.LiveAt(o)||o==a)continue;
            bool direct=SceneDb.ObjAttachTo[o]==actor||SceneDb.RiderParent(o)==actor;
            if(direct&&!owners.Contains(SceneDb.Objects.IdAt(o).Value))return false;
            if(!direct&&(owners.Contains(SceneDb.ObjAttachTo[o].Value)||
                owners.Contains(SceneDb.RiderParent(o).Value)))return false;
            if((GraftRoot(o)==a||(allowGrafts&&SceneDb.ObjSeamAppendOwner[o]==actor))&&!owners.Contains(SceneDb.Objects.IdAt(o).Value))return false;
        }
        var allParts=new HashSet<uint>();
        // Ascending object and part order matches the scene capture.
        var ordered=new List<uint>(owners);ordered.Sort((x,y)=>new DbId(x).Index.CompareTo(new DbId(y).Index));
        foreach(uint value in ordered)
        {
            var owner=new DbId(value);int o=owner.Index;
            var model=SceneDb.ObjModel[o];int first=SceneDb.ObjPartFirst[o],n=SceneDb.ObjPartCount[o];
            if(!SceneDb.Objects.Valid(owner)||SceneDb.ObjScene[o]!=scene||SceneDb.ObjKindOf[o]!=ObjKind.Model||
                model==null||model.Refusals!=0||SceneDb.ObjLodShown[o]!=0||first<=0||n<=0||
                n!=model.Nodes.Length||n>ActorClearanceReference.MaxParts||(long)first+n>SceneDb.Parts.High)return false;
            var nodes=new HashSet<int>();
            for(int p=first;p<first+n;p++)
            {
                if(work>=budget)return false;work++;
                int node=SceneDb.PartNode[p],parent=SceneDb.PartParent[p];
                if(!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=owner||!ReferenceEquals(SceneDb.PartModel[p],model)||
                    (uint)node>=(uint)n||!nodes.Add(node)||SceneDb.PartMerged[p]||!SceneDb.PartEnabled[p]||
                    (parent!=-1&&(parent<first||parent>=p))||!allParts.Add(SceneDb.Parts.IdAt(p).Value))return false;
                nodesOut?.Add(SceneDb.Parts.IdAt(p).Value);
                var nd=model.Nodes[node];var mesh=SceneDb.PartMeshDef[p];
                if(nd.Kind==NodeKind.Dummy)
                {
                    if(nd.Mesh!=null||mesh!=null||DrawRecipe.Held(SceneDb.PartRecipe[p]))return false;
                    continue;
                }
                bool skin=nd.Kind==NodeKind.Skin;
                if(!skin&&nd.Kind!=NodeKind.TriMesh)return false;
                if(nd.Mesh==null||(!skin&&mesh==null)||!nd.Mesh.Render||nd.Mesh.WalkMesh||
                    (mesh!=null&&(!mesh.Render||mesh.WalkMesh))||
                    (skin&&owner!=actor&&(!allowGrafts||!EndpointPlainGraft(actor,owner)))||expected.Count>=ActorClearanceReference.MaxParts)return false;
                int r=SceneDb.PartRecipe[p];
                if(!DrawRecipe.Held(r)||(DrawRecipe.Flags(r)&
                    (RecipeFlag.Dangly|RecipeFlag.AnimMesh|RecipeFlag.Wash|RecipeFlag.Beaming))!=0||
                    ((DrawRecipe.Flags(r)&RecipeFlag.Skinned)!=0)!=skin)return false;
                expected.Add(new(value,SceneDb.Parts.IdAt(p).Value,skin,r,DrawRecipe.Gen(r),DrawRecipe.Range(r)));
            }
        }
        // Refuse live parts of these owners outside the declared tree.
        for(int p=1;p<SceneDb.Parts.High;p++)
        {
            if(work>=budget)return false;work++;
            if(SceneDb.Parts.LiveAt(p)&&owners.Contains(SceneDb.PartObj[p].Value)&&
                !allParts.Contains(SceneDb.Parts.IdAt(p).Value))return false;
        }
        return expected.Count>0;
    }
    // One origin, one executed interval. Unit root scale and ideal unit
    // root rotation make the actor-local skin radius a world-axis radius.
    // ObservedInventory is NOT complete native inventory or swept proof.
    internal static UnifiedEnvelopeResult TryUnifiedEnvelope(TemporalPoseResult association,TemporalPoseStamp pose,
        ActorPartEnvelope[] parts,IReadOnlyList<ActorPoseReference.SkinIdentity> resources,GeometryGap gaps,
        ref int work,int budget,out UnifiedEnvelope result,bool numeric=false)
    {
        result=default;
        var actor=new DbId(pose.Owner);var scene=new DbId(pose.Scene);
        if(association!=TemporalPoseResult.OrderedSample||!ExecutedRun(actor,pose,out var run))
            return UnifiedEnvelopeResult.TemporalRefused;
        int a=actor.Index;var root=_envelopeRoot[a];
        double q=SceneDb.ObjRot[a].LengthSquared();
        if(root.Owner!=pose.Owner||root.Token!=pose.Begin||root.Scale!=1||SceneDb.ObjScale[a]!=1||
            root.Writer!=_rigidWriter[a]||root.Writer==long.MaxValue||
            !double.IsFinite(q)||Math.Abs(q-1)>1e-5||!SceneDb.ObjAttachTo[a].IsNull)
            return UnifiedEnvelopeResult.TemporalRefused;
        var stamp=(SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,SceneDb.Scenes.MarkClock,DrawRecipe.ContentSerial);
        if((gaps&~(GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material))!=0||
            !EnvelopeInventory(scene,actor,ref work,budget,out var expected)||expected.Count!=parts.Length)
            return UnifiedEnvelopeResult.InventoryRefused;
        var skins=new List<ActorPartEnvelope>();var rigid=new List<EnvelopePart>();
        var skinIds=new List<ActorPoseReference.SkinIdentity>();
        var seen=new HashSet<uint>();int nextSkin=0;
        for(int i=0;i<parts.Length;i++)
        {
            var p=parts[i];var e=expected[i];
            if(p.Part!=e.Part||p.Object!=e.Owner||!seen.Add(p.Part)||
                p.Role!=(e.Owner==pose.Owner?ActorPartRole.Body:ActorPartRole.Attachment))
                return UnifiedEnvelopeResult.InventoryRefused;
            if(e.Skin)
            {
                if(nextSkin>=resources.Count)return UnifiedEnvelopeResult.InventoryRefused;
                var r=resources[nextSkin++];
                if(r.Part!=e.Part||r.Recipe!=e.Recipe||r.RecipeGeneration!=e.Generation||r.Range!=e.Range)
                    return UnifiedEnvelopeResult.InventoryRefused;
                skins.Add(p);skinIds.Add(r);
            }
            else rigid.Add(e);
        }
        if(nextSkin!=resources.Count)return UnifiedEnvelopeResult.InventoryRefused;
        float from=run.Before.Time,to=run.Posed.Time;double radius=0;
        if(skins.Count>0)
        {
            // Per-skin validation also checks actual pose producer and
            // effective arena generation. The union supplies association.
            if(!TryExecutedSkinRange(IntegratedSkinResult.StageSample,pose,skins.ToArray(),skinIds,
                ref work,budget,out var skin)||skin.From!=from||skin.To!=to)return UnifiedEnvelopeResult.RangeRefused;
            radius=skin.Radius;
        }
        var rigidIds=new List<RigidRangeObservation>();
        foreach(var e in rigid)
        {
            if(!TryExecutedRigidRange(association,pose,new DbId(e.Part),ref work,budget,out var r)||
                r.From!=from||r.To!=to||r.Mesh.Recipe!=e.Recipe||r.Mesh.RecipeGeneration!=e.Generation||
                r.Mesh.Range!=e.Range)return UnifiedEnvelopeResult.RangeRefused;
            rigidIds.Add(r.Mesh);radius=Math.Max(radius,r.Radius);
        }
        if(!EnvelopeInventory(scene,actor,ref work,budget,out var again)||
            !System.Linq.Enumerable.SequenceEqual(expected,again))return UnifiedEnvelopeResult.Changed;
        foreach(var r in rigidIds)
            if(!MeshArena.HostRangeMatches(r.Range,r.RangeGeneration))return UnifiedEnvelopeResult.Changed;
        foreach(var r in skinIds)
            if(!MeshArena.HostRangeMatches(r.Range,r.RangeGeneration)||
                !CX.Alloy.AlloyRenderer.TryDbBoneEvidence(r.BoneBase,r.Part,out var palette)||palette!=r.Palette)
                return UnifiedEnvelopeResult.Changed;
        double sampleRadius=0;
        bool sampleAvailable=numeric&&TryEnvelopeNumericSample(actor,expected,skinIds,rigidIds,
            ref work,budget,out sampleRadius);
        if(stamp!=(SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,SceneDb.Scenes.MarkClock,DrawRecipe.ContentSerial)||
            !ExecutedRun(actor,pose,out var final)||final!=run||_envelopeRoot[a]!=root||
            !CameraRegionalSweep.Bounds(SceneDb.ObjWorld[a].Translation,SceneDb.ObjWorld[a].Translation,radius,out _,out _))
            return UnifiedEnvelopeResult.Changed;
        result=new(from,to,skins.Count,rigid.Count,radius,sampleAvailable,sampleAvailable?sampleRadius:0);
        return UnifiedEnvelopeResult.ObservedInventory;
    }
}
#endif
