#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using CX.Alloy.Db;
using CX.Alloy.Mdl;

namespace CX.Services.WorldCollision;

// Query-only integration. Game thread, after the scene's transforms are composed.
// The result is NOT permission to move: incomplete queries are never clear,
// and initial contact requires an independent escape/penetration policy.
internal static class CameraWorldGeometry
{
    internal readonly record struct Result(bool Complete, EnvelopeContact Contact, float Fraction,
        DbId Object, DbId Part, int Triangle, int Tested, int Degenerate, int FallbackParts);

    private sealed class MeshLayout
    {
        internal readonly bool Aligned;
        internal MeshLayout(MeshDef mesh)
        {
            if (mesh.Indices.Length % 3 != 0 || mesh.Faces.Length != mesh.Indices.Length / 3) return;
            for (int i = 0; i < mesh.Faces.Length; i++)
            {
                ref FaceDef f = ref mesh.Faces[i];
                if ((uint)f.V0 >= (uint)mesh.Positions.Length || (uint)f.V1 >= (uint)mesh.Positions.Length ||
                    (uint)f.V2 >= (uint)mesh.Positions.Length || (uint)f.V0 != mesh.Indices[i * 3] || (uint)f.V1 != mesh.Indices[i * 3 + 1] ||
                    (uint)f.V2 != mesh.Indices[i * 3 + 2]) return;
            }
            Aligned = true;
        }
    }
    // Immutable mesh content, weak keys so model eviction needs no new owner.
    private static readonly ConditionalWeakTable<MeshDef, MeshLayout> Layouts = new();
    [ThreadStatic] private static int[]? _objects, _faces;
    private const int FaceCapacity = 2048, TriangleBudget = 32768;

    internal static Result Sweep(DbId scene, in CameraEnvelope envelope, Vector3 delta)
    {
        if (!SceneDb.Scenes.Valid(scene) || !SceneDb.SceneIsWorld[scene.Index] || !HitFeed.Armed ||
            !envelope.TrySweptBounds(delta, out Vector3 lo, out Vector3 hi))
            return new(false, EnvelopeContact.Invalid, float.NaN, default, default, -1, 0, 0, 0);
        return Visit(scene, envelope, delta, lo, hi, null);
    }

    // Only the game thread may capture. A local box must contain every later
    // sweep; the immutable window refuses candidates outside that coverage.
    internal static CameraMotionWindow? Capture(DbId scene, MotionOwner owner, long tick,
        in CameraEnvelope envelope, Vector3 root, Vector3 padding)
    {
        if (!SceneDb.Scenes.Valid(scene) || !SceneDb.SceneIsWorld[scene.Index] || !HitFeed.Armed ||
            !FiniteWallFace.Finite(padding) || padding.X < 0 || padding.Y < 0 || padding.Z < 0 ||
            !envelope.TrySweptBounds(Vector3.Zero, out var lo, out var hi)) return null;
        lo -= padding; hi += padding;
        var triangles = new List<MotionTriangle>();
        var result = Visit(scene, envelope, Vector3.Zero, lo, hi, triangles);
        return CameraMotionWindow.Create(owner,tick,envelope,root,lo,hi,CollectionsMarshal.AsSpan(triangles),result.Complete);
    }

    private static Result Visit(DbId scene, in CameraEnvelope envelope, Vector3 delta,
        Vector3 lo, Vector3 hi, List<MotionTriangle>? capture)
    {
        HitFeed.Sync();
        int[] objects = _objects ??= new int[HitGrid.MaxQuery];
        int[] faces = _faces ??= new int[FaceCapacity];
        int n = HitGrid.QueryBox(lo, hi, objects, out bool complete);
        var result = new Result(complete, EnvelopeContact.Clear, float.NaN, default, default, -1, 0, 0, 0);
        for (int k = 0; k < n; k++)
        {
            int o = objects[k];
            if (!SceneDb.Objects.LiveAt(o) || SceneDb.ObjScene[o] != scene ||
                !SceneDb.HitObjStatic[o] || !SceneDb.ObjVisible[o] ||
                SceneDb.ObjKindOf[o] != ObjKind.Model ||
                (SceneDb.HitObjClass[o] & (HitTest.ClassCharacter | HitTest.ClassEffect | HitTest.ClassDoor)) != 0 ||
                !SceneDb.ObjAttachTo[o].IsNull ||
                DbAnim.GraftRoot(o) != o) continue;
            if (!Touches(lo, hi, SceneDb.HitObjBMin[o], SceneDb.HitObjBMax[o])) continue;
            DbId owner = SceneDb.Objects.IdAt(o);
            int first = SceneDb.ObjPartFirst[o], end = first + SceneDb.ObjPartCount[o];
            for (int p = first; p < end; p++)
            {
                if (!SceneDb.Parts.LiveAt(p) || SceneDb.PartObj[p] != owner || SceneDb.PartMerged[p] ||
                    !Enabled(first, p) || SceneDb.PartAlpha[p] <= 0f || HitTest.IsWater(p)) continue;
                if (SceneDb.PartModel[p] is not { } model ||
                    (uint)SceneDb.PartNode[p] >= (uint)model.Nodes.Length) continue;
                NodeDef node = model.Nodes[SceneDb.PartNode[p]];
                // Initial scope: rigid rendered static triangles, NOT invisible
                // walkmeshes, trigger prisms, skin, dangly or morph geometry.
                if (node.Kind != NodeKind.TriMesh || node.Mesh is not { } authored) continue;
                MeshDef mesh = SceneDb.PartMeshDef[p] is { Indices.Length: > 0 } drawn ? drawn : authored;
                if (!mesh.Render || mesh.WalkMesh || mesh.Indices.Length == 0) continue;
                Matrix4x4 world = SceneDb.PartWorld[p];
                if (!Matrix4x4.Invert(world, out Matrix4x4 inverse) ||
                    !LocalBounds(lo, hi, inverse, out Vector3 localLo, out Vector3 localHi))
                { result = result with { Complete = false }; continue; }
                if (!Touches(localLo, localHi, SceneDb.HitPartBMin[p], SceneDb.HitPartBMax[p])) continue;
                bool aligned = Layouts.GetValue(mesh, static m => new MeshLayout(m)).Aligned;
                int count = 0;
                bool full = true;
                if (aligned) count = MeshBvh.Overlap(mesh, localLo, localHi, faces, out full);
                // The BVH indexes hit-test faces, not necessarily the draw list.
                // A full buffer or a different draw list uses an exact scan instead.
                if (full)
                {
                    result = result with { FallbackParts = result.FallbackParts + 1 };
                    count = mesh.Indices.Length / 3;
                    if (mesh.Indices.Length % 3 != 0) result = result with { Complete = false };
                }
                for (int j = 0; j < count; j++)
                {
                    if (result.Tested >= TriangleBudget) return result with { Complete = false };
                    int triangle = full ? j : faces[j];
                    int i = triangle * 3;
                    result = result with { Tested = result.Tested + 1 };
                    if ((uint)triangle >= (uint)(mesh.Indices.Length / 3) ||
                        mesh.Indices[i] >= mesh.Positions.Length ||
                        mesh.Indices[i + 1] >= mesh.Positions.Length ||
                        mesh.Indices[i + 2] >= mesh.Positions.Length)
                    { result = result with { Complete = false }; continue; }
                    Vector3 a = Vector3.Transform(mesh.Positions[mesh.Indices[i]], world);
                    Vector3 b = Vector3.Transform(mesh.Positions[mesh.Indices[i + 1]], world);
                    Vector3 c = Vector3.Transform(mesh.Positions[mesh.Indices[i + 2]], world);
                    if (!FiniteWallFace.Finite(a) || !FiniteWallFace.Finite(b) || !FiniteWallFace.Finite(c))
                    { result = result with { Complete = false }; continue; }
                    if (!Touches(lo, hi, Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)))) continue;
                    if (capture != null)
                    {
                        if (capture.Count == CameraMotionWindow.MaxTriangles) return result with { Complete = false };
                        capture.Add(new(a,b,c));
                        continue;
                    }
                    var contact = envelope.SweepTriangle(a, b, c, delta, out float fraction);
                    if (contact == EnvelopeContact.Invalid)
                    {
                        result = result with { Degenerate = result.Degenerate + 1, Complete = false };
                        continue;
                    }
                    if ((contact is EnvelopeContact.Impact or EnvelopeContact.InitialContact) &&
                        (result.Contact == EnvelopeContact.Clear || fraction < result.Fraction ||
                         contact == EnvelopeContact.InitialContact && result.Contact != EnvelopeContact.InitialContact))
                        result = result with { Contact = contact, Fraction = fraction, Object = owner,
                            Part = SceneDb.Parts.IdAt(p), Triangle = triangle };
                }
            }
        }
        return result;
    }

    private static bool Enabled(int first, int p)
    {
        for (int i = p; i >= first; i = SceneDb.PartParent[i])
        {
            if (!SceneDb.PartEnabled[i]) return false;
            if (SceneDb.PartParent[i] >= i) return false;
        }
        return true;
    }

    private static bool Touches(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
        a.X <= d.X && b.X >= c.X && a.Y <= d.Y && b.Y >= c.Y && a.Z <= d.Z && b.Z >= c.Z;

    // Transform all eight corners, not just min/max; rotation and mirror
    // transforms otherwise produce false broadphase misses.
    private static bool LocalBounds(Vector3 lo, Vector3 hi, Matrix4x4 inv, out Vector3 a, out Vector3 b)
    {
        a = new(float.PositiveInfinity); b = new(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = Vector3.Transform(new Vector3((i & 1) == 0 ? lo.X : hi.X,
                (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z), inv);
            if (!FiniteWallFace.Finite(p)) return false;
            a = Vector3.Min(a, p); b = Vector3.Max(b, p);
        }
        return true;
    }
}
#endif
