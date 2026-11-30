#if CX_CLEARANCE_PREVIEW
using System;
using System.Numerics;
using CX.Alloy.Db;
using CX.Alloy.Mdl;
using CX.Engine;
using CX.Framework;
using CX.Services.Anim;
using CX.Services.Camera;
using CX.Alloy.Seam;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

internal static class PeninsulaClearance
{
    private static Boundary? _boundary;
    private static long _retryAt;
    private static int _decisions;
    private static bool _lastBlocked;

    internal static bool Filter(IntPtr player, Vector2 request, ExtenderLog log)
    {
        if (!TryAttest(player, log, requireNearbyDesired: true, out _, out Vector3 root, out Vector3 desired)) return false;

        var creature = new CNWCCreature(player);
        Vector2 travel = request * StepGuardService.PreviewLookAhead(creature, new CNWCObject(player));
        bool blocked = Blocks(root, desired, travel);
        if (blocked != _lastBlocked && _decisions < 40)
        {
            _lastBlocked = blocked;
            _decisions++;
            log.Info(FormattableString.Invariant($"[wcs-clearance] frame={RenderSnapshot.FrameSeq} action={(blocked ? "block" : "allow")} root={root} desired={desired} wish={travel} server={creature.PathFromServer} waypoints={creature.WaypointCount} correction={creature.CorrectionMs}"));
        }
        return blocked;
    }

    internal static bool TryAttest(IntPtr player, ExtenderLog log, bool requireNearbyDesired, out CNWCArea attestedArea,
        out Vector3 root, out Vector3 desired)
    {
        attestedArea = default;
        desired = default;
        var actor = new CNWCObject(player);
        root = actor.Position;
        if (!(requireNearbyDesired ? RootNear(root) : InTrialApproach(root))) return false;
        IntPtr module = CameraService.Module();
        var scope = JumpTerrainRules.Scope(module, player);
        if (scope.Area == IntPtr.Zero) return false;
        var area = new CNWCArea(scope.Area);
        if (!area.Resref[..12].SequenceEqual("thepeninsula"u8) || area.Resref[12] != 0) return false;
        var creature = new CNWCCreature(player);
        var path = creature.Pathfind;
        if (creature.CorrectionMs != 0) return false;
        if (path.IsNull || path.Appearance != 6)
        {
            NoteUnverified(log, "appearance");
            return false;
        }
        desired = creature.DesiredPos;
        if (requireNearbyDesired && (!RootNear(desired) || Vector3.DistanceSquared(root, desired) > .20f * .20f))
        {
            NoteUnverified(log, "desired position");
            return false;
        }

        var scene = new DbId(scope.Scene);
        IntPtr gob = PoseService.GobOf(player);
        DbId body = gob == IntPtr.Zero ? default : Facade.ObjectId(gob);
        if (!SceneDb.Objects.Valid(body) || body != FirstPersonVisibility.TrackedBody ||
            SceneDb.ObjScene[body.Index] != scene || MathF.Abs(SceneDb.ObjScale[body.Index] - 1f) > .01f ||
            !float.IsFinite(SceneDb.ObjScale[body.Index]))
        {
            NoteUnverified(log, "body identity or scale");
            return false;
        }

        if (_boundary?.Matches(area, scene, body) != true)
        {
            _boundary = null;
            long now = Environment.TickCount64;
            if (now < _retryAt) return false;
            _retryAt = now + 1000;
            _boundary = Find(area, scene, body, player, root, path.SpaceArgs[1], log);
            if (_boundary == null) return false;
        }

        attestedArea = area;
        return true;
    }

    private static void NoteUnverified(ExtenderLog log, string reason)
    {
        long now = Environment.TickCount64;
        if (now < _retryAt) return;
        _retryAt = now + 1000;
        log.Info($"[wcs-clearance] unverified {reason}");
    }

    private static Boundary? Find(CNWCArea area, DbId scene, DbId body, IntPtr player,
        Vector3 root, float height, ExtenderLog log)
    {
        var facade = WallFrameTrace.Facade.Find(scene);
        if (facade == null)
        {
            log.Info("[wcs-clearance] unverified facade");
            return null;
        }
        foreach (var face in facade.Faces)
            if (MathF.Abs(face.A.Y - FaceY) > GeometryTolerance ||
                MathF.Abs(face.B.Y - FaceY) > GeometryTolerance ||
                MathF.Abs(face.C.Y - FaceY) > GeometryTolerance)
            {
                log.Info("[wcs-clearance] unverified facade alignment");
                return null;
            }

        DbId owner = facade.Owner;
        int first = SceneDb.ObjPartFirst[owner.Index], count = SceneDb.ObjPartCount[owner.Index];
        for (int i = first; i < first + count; i++)
        {
            if (!SceneDb.Parts.LiveAt(i) || SceneDb.PartObj[i] != owner ||
                SceneDb.PartModel[i] is not { } model) continue;
            int node = SceneDb.PartNode[i];
            if ((uint)node >= model.Nodes.Length || model.Nodes[node] is not
                { Kind: NodeKind.Aabb, Aabb: not null, Mesh: { WalkMesh: true } mesh } ||
                !string.Equals(model.Nodes[node].Name, "colmesh38", StringComparison.OrdinalIgnoreCase)) continue;
            Matrix4x4 world = SceneDb.PartWorld[i];
            if (!VerifiedEdge(mesh, world)) continue;
            var segmentStart = new Vector3(root.X, FaceY + .8f, FloorZ);
            var segmentEnd = new Vector3(root.X, FaceY + .22f, FloorZ);
            if (!WalkCells.Clip(i, ref segmentStart, ref segmentEnd)) continue;
            if (!StepGuardService.PreviewBoundary(area, player, root.X, height, out int clear, out int cross))
            {
                log.Info($"[wcs-clearance] unverified native bracket clear={clear} cross={cross}");
                return null;
            }
            log.Info(FormattableString.Invariant($"[wcs-clearance] verified scene={scene.Value} area={area.Id} hull_part={i} facade_part={facade.Part} probe_x={root.X:F4} clear={clear} cross={cross} support={Support:F2}"));
            return new(area.Ptr, area.Id, scene, body, facade, SceneDb.Parts.IdAt(i), mesh, world);
        }
        log.Info("[wcs-clearance] unverified embedded boundary");
        return null;
    }

    private static bool VerifiedEdge(MeshDef mesh, Matrix4x4 world)
    {
        const int walk = 54, wall = 38;
        if (mesh.Faces.Length <= walk || mesh.Indices.Length < (walk + 1) * 3 ||
            !JumpTerrainRules.TryWalkable(mesh.Faces[walk].Surface, out bool walkable) || !walkable ||
            !JumpTerrainRules.TryWalkable(mesh.Faces[wall].Surface, out bool wallWalkable) || wallWalkable) return false;
        Span<Vector3> floor = stackalloc Vector3[3], blocked = stackalloc Vector3[3];
        for (int j = 0; j < 3; j++)
        {
            uint a = mesh.Indices[walk * 3 + j], b = mesh.Indices[wall * 3 + j];
            if (a >= mesh.Positions.Length || b >= mesh.Positions.Length) return false;
            floor[j] = Vector3.Transform(mesh.Positions[a], world);
            blocked[j] = Vector3.Transform(mesh.Positions[b], world);
        }
        const float tol = GeometryTolerance;
        for (int i = 0; i < 3; i++)
        {
            Vector3 a = floor[i], b = floor[(i + 1) % 3];
            for (int j = 0; j < 3; j++)
            {
                Vector3 c = blocked[j], d = blocked[(j + 1) % 3];
                bool same = Vector3.DistanceSquared(a, c) <= tol * tol && Vector3.DistanceSquared(b, d) <= tol * tol;
                bool reversed = Vector3.DistanceSquared(a, d) <= tol * tol && Vector3.DistanceSquared(b, c) <= tol * tol;
                if ((same || reversed) && ExpectedEdge(a, b, floor[(i + 2) % 3], blocked[(j + 2) % 3]))
                    return true;
            }
        }
        return false;
    }

    private sealed class Boundary(IntPtr areaPtr, uint areaId, DbId scene, DbId body,
        WallFrameTrace.Facade facade, DbId part, MeshDef mesh, Matrix4x4 world)
    {
        internal bool Matches(CNWCArea area, DbId currentScene, DbId currentBody)
        {
            if (area.Ptr != areaPtr || area.Id != areaId || currentScene != scene || currentBody != body ||
                !facade.Matches(scene) || !SceneDb.Parts.Valid(part) || SceneDb.PartObj[part.Index] != facade.Owner ||
                SceneDb.PartWorld[part.Index] != world || SceneDb.PartModel[part.Index] is not { } model)
                return false;
            int node = SceneDb.PartNode[part.Index];
            return (uint)node < model.Nodes.Length && model.Nodes[node].Mesh == mesh;
        }
    }
}
#endif
