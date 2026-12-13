#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy.Db;
using CX.Alloy.Mdl;

namespace CX.Services.WorldCollision;

internal readonly record struct DrawTriangle(DbId Object, DbId Part, int Index, MotionTriangle Triangle,
    ObstacleEvidence Evidence = ObstacleEvidence.None);

/// <summary>Cold game-thread reference scan over composed scene records. Static
/// rigid mesh definitions only; not a GPU readback or live authorization source.
/// The picking grid is queried ONLY for comparison, never for selection.</summary>
internal static class CameraDrawReference
{
    internal sealed class Result
    {
        private readonly DrawTriangle[] _triangles;
        internal ReadOnlySpan<DrawTriangle> Triangles => _triangles;
        internal GeometryGap ScanGaps { get; }
        internal bool GridComplete { get; }
        internal int MissingGrid { get; }
        internal int OutsideHitBounds { get; }
        // Compare owned geometry values, not hashes, slot-only identities or
        // picking-grid metadata. This only detects differences at the samples.
        internal bool SameObservedGeometry(Result other) =>
            ScanGaps==other.ScanGaps && Triangles.SequenceEqual(other.Triangles);
        // Even a clean scoped scan does not attest full world completeness.
        internal GeometryGap Gaps => ScanGaps | GeometryGap.SceneInventory |
            GeometryGap.Material | GeometryGap.Dynamic;
        internal Result(List<DrawTriangle> triangles, GeometryGap gaps,
            bool gridComplete, int missingGrid, int outsideHitBounds)
        {
            _triangles = triangles.ToArray(); ScanGaps = gaps;
            GridComplete = gridComplete; MissingGrid = missingGrid; OutsideHitBounds = outsideHitBounds;
        }
    }

    private const int WorkBudget = 262144;
    private static bool Ordered(Vector3 lo, Vector3 hi) =>
        FiniteWallFace.Finite(lo) && FiniteWallFace.Finite(hi) &&
        lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z;
    private static bool Contains(Vector3 lo, Vector3 hi, Vector3 p) =>
        p.X >= lo.X && p.Y >= lo.Y && p.Z >= lo.Z &&
        p.X <= hi.X && p.Y <= hi.Y && p.Z <= hi.Z;
    private static bool Touches(Vector3 lo, Vector3 hi, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 min = Vector3.Min(a, Vector3.Min(b,c)), max = Vector3.Max(a, Vector3.Max(b,c));
        return min.X <= hi.X && max.X >= lo.X && min.Y <= hi.Y && max.Y >= lo.Y &&
            min.Z <= hi.Z && max.Z >= lo.Z;
    }

    internal static Result Scan(DbId scene, Vector3 lo, Vector3 hi) => ScanCore(scene,lo,hi,false);

    // Expanded obstacle observation uses the SAME draw enumeration. Keep
    // old static comparison scope for diagnosing legacy picking omissions.
    internal static Result ScanObstacles(DbId scene, Vector3 lo, Vector3 hi) => ScanCore(scene,lo,hi,true);
    // Final-fold observation: do not refresh the picking feed or query its grid.
    internal static Result ScanFoldedObstacles(DbId scene,Vector3 lo,Vector3 hi) => ScanCore(scene,lo,hi,true,false);

    // Fresh, synchronous reference review. Never expose a reusable live
    // snapshot or infer a future validity interval from an observed frame.
    internal static (GeometryRevision Revision, GeometryGap Gaps, int Count, GeometrySweep Sweep)
        ReviewObstacles(GeometryCaptureOwner owner,DbId scene,long tick,Vector3 lo,Vector3 hi,
            Vector3 start,Vector3 finish,double radius)
    {
        var ticket=owner.BeginCapture(scene.Value,tick);
        if (ticket==default)
            return (default,GeometryGap.SceneInventory,0,owner.Review(null,tick,tick,start,finish,radius));
        var result=ScanObstacles(scene,lo,hi);
        var triangles=new MotionTriangle[result.Triangles.Length];
        for (int i=0;i<triangles.Length;i++) triangles[i]=result.Triangles[i].Triangle;
        var snapshot=owner.FinishCapture(ticket,tick+1,lo,hi,triangles,result.Gaps);
        return (ticket,result.Gaps,triangles.Length,owner.Review(snapshot,tick,tick,start,finish,radius));
    }

    // Separate cold observation of the PRIMARY tile model's authored AABB faces.
    // Standalone WOK objects, doors, placeables and native overrides are not
    // attested here. Even identical render geometry does not prove solidity.
    internal sealed class WalkmeshSample
    {
        private readonly WalkmeshFaceObservation[] _faces;
        private readonly int _missing,_work;
        internal GeometryGap Gaps { get; }
        internal WalkmeshSample(List<WalkmeshFaceObservation> faces,int missing,int work,GeometryGap gaps)
        { _faces=faces.ToArray();_missing=missing;_work=work;Gaps=gaps; }
        internal bool Same(WalkmeshSample other)=>Gaps==other.Gaps&&_missing==other._missing&&
            _work==other._work&&_faces.AsSpan().SequenceEqual(other._faces);
        internal PhysicalSurfaceSummary CompareDraw(Result draw)
        {
            var keys=new HashSet<PhysicalFaceKey>();
            foreach(var t in draw.Triangles)keys.Add(PhysicalSurfaceReference.Key(t.Object.Value,t.Triangle));
            var ids=new HashSet<int>();int exact=0;
            foreach(var f in _faces)
            {
                ids.Add(f.Surface);
                if(keys.Contains(PhysicalSurfaceReference.Key(f.Owner,f.Triangle)))exact++;
            }
            return new(true,_faces.Length,exact,ids.Count,_missing,_work,Gaps);
        }
    }

    internal static WalkmeshSample ScanTileWalkmesh(DbId scene,Vector3 lo,Vector3 hi)
    {
        var found=new List<WalkmeshFaceObservation>();
        // Permanent gaps for native coverage, active surface columns and
        // moving obstacles. A face inventory must not clear these.
        GeometryGap gaps=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
        int missing=0,work=0;
        WalkmeshSample Finish()=>new(found,missing,work,gaps);
        WalkmeshSample Budget(){gaps|=GeometryGap.Budget;return Finish();}
        if(!SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index]||!Ordered(lo,hi))
        {gaps|=GeometryGap.Malformed;return Finish();}
        for(int t=1;t<SceneDb.Tiles.High;t++)
        {
            if(++work>WorkBudget)return Budget();
            if(!SceneDb.Tiles.LiveAt(t)||SceneDb.TileScene[t]!=scene||SceneDb.TileIsBorder[t])continue;
            var owner=SceneDb.TileObj[t];var model=SceneDb.TileModel[t];
            if(!SceneDb.Objects.Valid(owner)||SceneDb.ObjScene[owner.Index]!=scene||
                model==null||model.Refusals!=0||!ReferenceEquals(model,SceneDb.ObjModel[owner.Index]))
            {missing++;gaps|=GeometryGap.Malformed;continue;}
            int first=SceneDb.ObjPartFirst[owner.Index],count=SceneDb.ObjPartCount[owner.Index];
            if(first<=0||count<=0||(long)first+count>SceneDb.Parts.High)
            {missing++;gaps|=GeometryGap.DrawBounds;continue;}
            bool seen=false;
            for(int p=first;p<first+count;p++)
            {
                if(++work>WorkBudget)return Budget();
                if(!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=owner)
                {gaps|=GeometryGap.Malformed;continue;}
                int n=SceneDb.PartNode[p];
                if(!ReferenceEquals(SceneDb.PartModel[p],model)||(uint)n>=(uint)model.Nodes.Length)
                {gaps|=GeometryGap.SceneInventory;continue;}
                var node=model.Nodes[n];
                if(node.Kind!=NodeKind.Aabb)continue;
                var mesh=node.Mesh;
                if(mesh==null||!mesh.WalkMesh||mesh.Render||SceneDb.PartMerged[p]||mesh.Faces.Length==0)
                {gaps|=GeometryGap.Malformed;continue;}
                seen=true;
                var world=SceneDb.PartWorld[p];
                for(int f=0;f<mesh.Faces.Length;f++)
                {
                    if(++work>WorkBudget)return Budget();
                    var face=mesh.Faces[f];
                    if(!PhysicalSurfaceReference.TryFace(mesh.Positions,face.V0,face.V1,face.V2,
                        face.Surface,world,out var triangle))
                    {gaps|=GeometryGap.Malformed;continue;}
                    if(!Touches(lo,hi,triangle.A,triangle.B,triangle.C))continue;
                    if(found.Count>=CameraGeometrySnapshot.MaxTriangles)return Budget();
                    found.Add(new(SceneDb.Tiles.IdAt(t).Value,owner.Value,SceneDb.Parts.IdAt(p).Value,
                        f,face.Surface,SceneDb.PartEnabled[p],triangle));
                }
            }
            if(!seen)missing++;
        }
        return Finish();
    }

    private static Result ScanCore(DbId scene, Vector3 lo, Vector3 hi, bool obstacles,bool syncGrid=true)
    {
        var found = new List<DrawTriangle>();
        if (!SceneDb.Scenes.Valid(scene) || !SceneDb.SceneIsWorld[scene.Index] ||
            !Ordered(lo,hi))
            return new(found,GeometryGap.SceneInventory,false,0,0);
        var indexed = new HashSet<int>();bool gridComplete=false;
        if(syncGrid)
        {
            HitFeed.Sync();
            var candidates=new int[HitGrid.MaxQuery];
            int n=HitGrid.QueryBox(lo,hi,candidates,out gridComplete);
            for(int k=0;k<n;k++)indexed.Add(candidates[k]);
        }
        GeometryGap gaps = GeometryGap.None;
        int missing = 0, outside = 0, tested = 0;
        for (int o=0;o<SceneDb.Objects.High;o++)
        {
            if (!SceneDb.Objects.LiveAt(o) || SceneDb.ObjScene[o]!=scene ||
                SceneDb.ObjKindOf[o]!=ObjKind.Model) continue;
            ObstacleEvidence objectEvidence=ObstacleEvidence.None;
            if (obstacles)
            {
                if (CameraObstacleEvidence.CharacterOwned(scene,o,out bool unknown)) continue;
                objectEvidence=CameraObstacleEvidence.Object(o,unknown);
                if ((objectEvidence&ObstacleEvidence.MotionUnverified)!=0) gaps|=GeometryGap.Dynamic;
                if (unknown) gaps|=GeometryGap.SceneInventory;
            }
            else if (!SceneDb.HitObjStatic[o] || !SceneDb.ObjVisible[o] ||
                (SceneDb.HitObjClass[o] & (HitTest.ClassCharacter|HitTest.ClassEffect|HitTest.ClassDoor))!=0 ||
                !SceneDb.ObjAttachTo[o].IsNull || DbAnim.GraftRoot(o)!=o) continue;
            DbId owner = SceneDb.Objects.IdAt(o);
            int first=SceneDb.ObjPartFirst[o], count=SceneDb.ObjPartCount[o];
            if (first<0 || count<0 || (long)first+count>SceneDb.Parts.High)
            { gaps |= GeometryGap.Malformed; continue; }
            for (int p=first;p<first+count;p++)
            {
                if (!SceneDb.Parts.LiveAt(p) || SceneDb.PartObj[p]!=owner)
                { gaps |= GeometryGap.Malformed; continue; }
                if (SceneDb.PartMerged[p]) continue;
                bool enabled=true;
                for (int parent=p;parent!=-1;parent=SceneDb.PartParent[parent])
                {
                    if (parent<first || parent>p || !SceneDb.Parts.LiveAt(parent) ||
                        SceneDb.PartObj[parent]!=owner || SceneDb.PartParent[parent]>=parent)
                    { gaps |= GeometryGap.Malformed; enabled=false; break; }
                    if (!SceneDb.PartEnabled[parent]) { enabled=false; break; }
                }
                if (!enabled) continue;
                if (!obstacles && (SceneDb.PartAlpha[p]<=0 || HitTest.IsWater(p))) continue;
                if (SceneDb.PartModel[p] is not { } model ||
                    (uint)SceneDb.PartNode[p]>=(uint)model.Nodes.Length)
                { gaps |= GeometryGap.Malformed; continue; }
                if (model.Refusals!=0) gaps |= GeometryGap.Malformed;
                NodeDef node=model.Nodes[SceneDb.PartNode[p]];
                // Merged bucket head geometry is already in model space.
                // Never reconstruct the original node mesh under its new pose.
                MeshDef? mesh=SceneDb.PartMeshDef[p];
                if (mesh==null)
                {
                    if (node.Mesh is { Render:true, WalkMesh:false, Indices.Length:>0 })
                        gaps |= GeometryGap.DrawBounds;
                    continue;
                }
                ObstacleEvidence evidence=objectEvidence;
                if (obstacles)
                {
                    evidence|=CameraObstacleEvidence.Part(p,mesh);
                    var classification=CameraMaterialContract.Review(mesh.Render,mesh.WalkMesh,
                        mesh.Indices.Length,node.Kind==NodeKind.TriMesh,evidence);
                    gaps|=classification.Gaps;
                    evidence=classification.Evidence;
                    if (classification.Role!=ObstacleMeshRole.DrawCandidate) continue;
                }
                else
                {
                    if (!mesh.Render || mesh.WalkMesh || mesh.Indices.Length==0) continue;
                    if (node.Kind!=NodeKind.TriMesh) { gaps |= GeometryGap.Dynamic; continue; }
                }
                Matrix4x4 world=SceneDb.PartWorld[p];
                if (world.M14!=0 || world.M24!=0 || world.M34!=0 || world.M44!=1)
                { gaps |= GeometryGap.Transform; continue; }
                if (mesh.Indices.Length%3!=0) gaps |= GeometryGap.Malformed;
                for (int k=0;k+2<mesh.Indices.Length;k+=3)
                {
                    if (++tested>WorkBudget) return new(found,gaps|GeometryGap.Budget,gridComplete,missing,outside);
                    uint ia=mesh.Indices[k], ib=mesh.Indices[k+1], ic=mesh.Indices[k+2];
                    if (ia>=mesh.Positions.Length || ib>=mesh.Positions.Length || ic>=mesh.Positions.Length)
                    { gaps |= GeometryGap.Malformed; continue; }
                    Vector3 a=mesh.Positions[ia], b=mesh.Positions[ib], c=mesh.Positions[ic];
                    Vector3 x=Vector3.Transform(a,world), y=Vector3.Transform(b,world), z=Vector3.Transform(c,world);
                    if (!FiniteWallFace.Finite(x)||!FiniteWallFace.Finite(y)||!FiniteWallFace.Finite(z))
                    { gaps |= GeometryGap.Transform; continue; }
                    if (!Touches(lo,hi,x,y,z)) continue;
                    if (found.Count>=CameraGeometrySnapshot.MaxTriangles)
                        return new(found,gaps|GeometryGap.Budget,gridComplete,missing,outside);
                    found.Add(new(owner,SceneDb.Parts.IdAt(p),k/3,new(x,y,z),evidence));
                    if(syncGrid&&!indexed.Contains(o))missing++;
                    if(!syncGrid)continue;
                    Vector3 pl=SceneDb.HitPartBMin[p], ph=SceneDb.HitPartBMax[p];
                    Vector3 ol=SceneDb.HitObjBMin[o], oh=SceneDb.HitObjBMax[o];
                    if (!Contains(pl,ph,a)||!Contains(pl,ph,b)||!Contains(pl,ph,c)||
                        !Contains(ol,oh,x)||!Contains(ol,oh,y)||!Contains(ol,oh,z)) outside++;
                }
            }
        }
        return new(found,gaps,gridComplete,missing,outside);
    }
}
#endif
