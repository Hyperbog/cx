#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using CX.Alloy.Db;
using CX.Alloy.Mdl;

namespace CX.Services.WorldCollision;

[Flags]
internal enum InventoryIssue
{
    None=0, Membership=1, Duplicate=2, Range=4, Owner=8, Parent=16,
    Attachment=32, Tile=64, MissingDraw=128, Merged=256, Disabled=512,
    NonDraw=1024, Walkmesh=2048, Unsupported=4096, Budget=8192, Malformed=16384
}
internal enum InventoryKind { Member,Object,Part,Tile,OrphanPart }

// Keep generation-bearing provenance and sampled structural values. This
// is not an inventory of engine objects missing entirely from CX tables.
internal readonly record struct InventoryRow(InventoryKind Kind,DbId Id,DbId Owner,
    DbId Related,InventoryIssue Issues,int FirstOrNode=0,int FacesOrCount=0,int DrawIndices=0);

internal sealed class CameraSceneInventory
{
    private const int WorkLimit=262144;
    internal sealed class Result
    {
        private readonly InventoryRow[] _rows;
        internal ReadOnlySpan<InventoryRow> Rows=>_rows;
        internal InventoryIssue Issues { get; }
        internal GeometryGap Gaps=>GeometryGap.SceneInventory |
            ((Issues&InventoryIssue.Budget)!=0?GeometryGap.Budget:0) |
            ((Issues&InventoryIssue.MissingDraw)!=0?GeometryGap.DrawBounds:0) |
            ((Issues&(InventoryIssue.Range|InventoryIssue.Owner|InventoryIssue.Parent|
                InventoryIssue.Malformed))!=0?GeometryGap.Malformed:0) |
            ((Issues&InventoryIssue.Unsupported)!=0?GeometryGap.Dynamic:0);
        internal Result(List<InventoryRow> rows,InventoryIssue issues)
        { _rows=rows.ToArray(); Issues=issues; }
        internal bool SameObservation(Result other) =>
            Issues==other.Issues && Rows.SequenceEqual(other.Rows);
    }

    // Cold, whole-scene DB reconciliation, independent of camera region and
    // hit-grid admission. Separate roles are not claims of solidity/coverage.
    internal static Result Audit(DbId scene)
    {
        var rows=new List<InventoryRow>();
        InventoryIssue issues=0;
        int budget=WorkLimit;
        bool Spend()=>--budget>=0;
        Result Stop()=>new(rows,issues|InventoryIssue.Budget);
        void Add(InventoryRow row) { rows.Add(row); issues|=row.Issues; }
        if (!SceneDb.Scenes.Valid(scene) || !SceneDb.SceneIsWorld[scene.Index])
            return new(rows,InventoryIssue.Membership);
        var members=new HashSet<DbId>();
        var claimed=new HashSet<DbId>();
        var tileOwners=new HashSet<DbId>();
        var cells=new HashSet<(int,int)>();
        var list=SceneDb.SceneObjects[scene.Index];
        if (list!=null)
            for(int i=0;i<list.Count;i++)
            {
                if (!Spend()) return Stop();
                var id=list[i]; InventoryIssue f=0;
                if (!members.Add(id)) f|=InventoryIssue.Duplicate;
                if (!SceneDb.Objects.Valid(id) || SceneDb.ObjScene[id.Index]!=scene)
                    f|=InventoryIssue.Membership;
                Add(new(InventoryKind.Member,id,scene,default,f));
            }
        for(int o=1;o<SceneDb.Objects.High;o++)
        {
            if (!Spend()) return Stop();
            if (!SceneDb.Objects.LiveAt(o) || SceneDb.ObjScene[o]!=scene) continue;
            var id=SceneDb.Objects.IdAt(o);
            InventoryIssue f=members.Contains(id)?0:InventoryIssue.Membership;
            int first=SceneDb.ObjPartFirst[o], count=SceneDb.ObjPartCount[o];
            var attach=SceneDb.ObjAttachTo[o];
            var parent=attach;
            for(int depth=0;!parent.IsNull;depth++)
            {
                if (!Spend()) return Stop();
                if (depth>=64 || parent==id || !SceneDb.Objects.Valid(parent) ||
                    SceneDb.ObjScene[parent.Index]!=scene)
                { f|=InventoryIssue.Attachment; break; }
                parent=SceneDb.ObjAttachTo[parent.Index];
            }
            bool range=count>=0 && (count==0 ||
                (first>0 && (long)first+count<=SceneDb.Parts.High));
            if (!range) f|=InventoryIssue.Range;
            if (SceneDb.ObjKindOf[o]==ObjKind.Model &&
                (SceneDb.ObjModel[o]==null || SceneDb.ObjModel[o]!.Refusals!=0))
                f|=InventoryIssue.Malformed;
            if (SceneDb.ObjKindOf[o]==ObjKind.Model && count==0 &&
                SceneDb.ObjModel[o] is { Nodes.Length:>0 }) f|=InventoryIssue.MissingDraw;
            Add(new(InventoryKind.Object,id,scene,attach,f,first,count,(int)SceneDb.ObjKindOf[o]));
            if (!range) continue;
            for(int p=first;p<first+count;p++)
            {
                if (!Spend()) return Stop();
                InventoryIssue pf=0;
                if (!SceneDb.Parts.LiveAt(p))
                { Add(new(InventoryKind.Part,default,id,default,InventoryIssue.Owner,p)); continue; }
                var part=SceneDb.Parts.IdAt(p);
                if (!claimed.Add(part)) pf|=InventoryIssue.Duplicate;
                if (SceneDb.PartObj[p]!=id) pf|=InventoryIssue.Owner;
                int up=SceneDb.PartParent[p];
                DbId parentPart=default;
                if (up!=-1)
                {
                    if (up<first || up>=p || !SceneDb.Parts.LiveAt(up) || SceneDb.PartObj[up]!=id)
                        pf|=InventoryIssue.Parent;
                    else parentPart=SceneDb.Parts.IdAt(up);
                }
                if (!SceneDb.PartEnabled[p]) pf|=InventoryIssue.Disabled;
                if (SceneDb.PartMerged[p]) pf|=InventoryIssue.Merged;
                var model=SceneDb.PartModel[p]; int n=SceneDb.PartNode[p];
                int faces=0,indices=0;
                if (model==null || (uint)n>=(uint)model.Nodes.Length || model.Refusals!=0)
                    pf|=InventoryIssue.Malformed;
                else
                {
                    var node=model.Nodes[n]; var draw=SceneDb.PartMeshDef[p];
                    indices=draw?.Indices.Length??0;
                    var authored=node.Mesh;
                    if (node.Kind==NodeKind.Aabb || authored?.WalkMesh==true || draw?.WalkMesh==true)
                    {
                        pf|=InventoryIssue.Walkmesh;
                        var mesh=authored??draw;
                        faces=mesh?.Faces.Length??0;
                        if (mesh==null) pf|=InventoryIssue.Malformed;
                        else foreach(var face in mesh.Faces)
                        {
                            if (!Spend()) return Stop();
                            int v=mesh.Positions.Length;
                            if ((uint)face.V0>=(uint)v || (uint)face.V1>=(uint)v ||
                                (uint)face.V2>=(uint)v) pf|=InventoryIssue.Malformed;
                        }
                    }
                    else if (authored!=null || draw!=null)
                    {
                        faces=authored?.Faces.Length??0;
                        if (authored?.Render==false || draw?.Render==false) pf|=InventoryIssue.NonDraw;
                        if (!SceneDb.PartMerged[p] && (authored?.Render==true || draw?.Render==true) &&
                            indices==0) pf|=InventoryIssue.MissingDraw;
                        if (node.Kind!=NodeKind.TriMesh) pf|=InventoryIssue.Unsupported;
                        if (indices%3!=0) pf|=InventoryIssue.Malformed;
                    }
                    else if (node.Kind==NodeKind.Reference || node.Kind==NodeKind.Trigger)
                        pf|=InventoryIssue.Unsupported;
                }
                Add(new(InventoryKind.Part,part,id,parentPart,pf,n,faces,indices));
            }
        }
        // Reverse ownership check catches parts outside the owner's range.
        // An invalid owner cannot even establish which scene owns the part.
        for(int p=1;p<SceneDb.Parts.High;p++)
        {
            if (!Spend()) return Stop();
            if (!SceneDb.Parts.LiveAt(p)) continue;
            var owner=SceneDb.PartObj[p]; var part=SceneDb.Parts.IdAt(p);
            if (!SceneDb.Objects.Valid(owner) ||
                (SceneDb.ObjScene[owner.Index]==scene && !claimed.Contains(part)))
                Add(new(InventoryKind.OrphanPart,part,owner,default,InventoryIssue.Owner));
        }
        for(int t=1;t<SceneDb.Tiles.High;t++)
        {
            if (!Spend()) return Stop();
            if (!SceneDb.Tiles.LiveAt(t) || SceneDb.TileScene[t]!=scene) continue;
            var owner=SceneDb.TileObj[t]; InventoryIssue f=0;
            int x=SceneDb.TileGridX[t], y=SceneDb.TileGridY[t];
            if (!cells.Add((x,y)) || !tileOwners.Add(owner)) f|=InventoryIssue.Duplicate;
            if (!SceneDb.Objects.Valid(owner) || SceneDb.ObjScene[owner.Index]!=scene ||
                SceneDb.TileModel[t]==null ||
                !ReferenceEquals(SceneDb.TileModel[t],SceneDb.ObjModel[owner.Index]))
                f|=InventoryIssue.Tile;
            Add(new(InventoryKind.Tile,SceneDb.Tiles.IdAt(t),owner,scene,f,x,y,SceneDb.TileOrient[t]));
        }
        return new(rows,issues);
    }
}
#endif
