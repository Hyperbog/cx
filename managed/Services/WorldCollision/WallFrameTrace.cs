#if CX_CONTACT_CAPTURE
using System;
using System.Diagnostics;
using System.Numerics;
using CX.Alloy.Db;
using CX.Alloy.Mdl;
using CX.Framework;

namespace CX.Services.WorldCollision;

// Only by-value data crosses from the camera solve to Alloy's published view.
internal static class WallFrameTrace
{
    internal readonly record struct Solve(long Frame, long Tick, DbId Camera, DbId Body, Vector3 Root,
        Vector3 Desired, Vector3 Eye, ExtenderLog Log);

    private static Solve? _pending;
    private static long _nextSample;
    [ThreadStatic] private static Draw? _active;
    [ThreadStatic] private static Facade? _facade;
    [ThreadStatic] private static long _retryAt;
    internal static bool Active => _active != null;
    internal static int WallPart => _active?.Target?.Part ?? -1;

    internal static void Track(ExtenderLog log, IntPtr player, DbId camera, DbId body, Vector3 root, Vector3 desired, Vector3 eye)
    {
        if (!NativeContactTrace.Observing(player) || camera.IsNull || !FiniteWallFace.Finite(root) ||
            root.Y is < 43.9f or > 45.0f || root.X is < 140f or > 143.22f) return;
        long now = Stopwatch.GetTimestamp();
        if (now < _nextSample) return;
        _nextSample = now + Stopwatch.Frequency / 30;
        _pending = new Solve(RenderSnapshot.FrameSeq, now, camera, body, root, desired, eye, log);
    }

    internal static void Match(RenderSnapshot.Frame frame)
    {
        var solve = _pending;
        _pending = null;
        if (solve is not { } s || s.Frame != frame.Index) return;
        for (int i = 0; i < frame.ViewCount; i++)
        {
            ref var view = ref frame.Views[i];
            if (!view.World || !view.Perspective || view.Camera != s.Camera) continue;
            view.ContactSolve = s;
            return;
        }
    }

    internal static Draw? Start(in RenderSnapshot.ViewRec view)
    {
        if (view.ContactSolve is not { } s) return null;
        try
        {
            if (_facade?.Matches(view.Scene) != true)
            {
                _facade = null;
                if (s.Tick >= _retryAt)
                {
                    _retryAt = s.Tick + Stopwatch.Frequency;
                    _facade = Facade.Find(view.Scene);
                    _facade?.Describe(s.Log, s.Frame);
                }
            }
            DbId follow = SceneDb.Cameras.Valid(view.Camera) ? SceneDb.CamFollow[view.Camera.Index] : default;
            if (follow != s.Body || !SceneDb.Objects.Valid(follow) || SceneDb.ObjScene[follow.Index] != view.Scene)
            { s.Log.Info($"[wcs-frame] frame={s.Frame} status=body_identity_unverified"); return null; }
            return _active = new Draw(s, view.Scene, follow, _facade);
        }
        catch (Exception ex) { s.Log.Info($"[wcs-frame] frame={s.Frame} status=target_error type={ex.GetType().Name}"); return null; }
    }

    internal static void Geometry(in Matrix4x4 vp, Vector3 drawEye)
    {
        var draw = _active;
        if (draw?.Target is not { } target) return;
        draw.DrawEye = drawEye;
        draw.Root = target.Measure(draw.Sample.Root);
        draw.Eye = target.Measure(drawEye);
        draw.Desired = target.Measure(draw.Sample.Desired);
        Span<Vector3> quad = stackalloc Vector3[4];
        if (!FiniteWallFace.NearQuad(vp, quad)) return;
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        foreach (var face in target.Faces) face.ClipNear(quad, ref min, ref max);
        if (float.IsFinite(min)) { draw.NearMin = min; draw.NearMax = max; }
    }

    internal static bool BodyDraw(int part, int slot, bool indirect)
    {
        var draw = _active;
        if (draw == null) return false;
        DbId owner = SceneDb.PartObj[part];
        bool local = owner == draw.Follow || (SceneDb.Objects.Valid(owner) &&
            SceneDb.ObjRunRoot[owner.Index] == draw.Follow);
        if (!local || !draw.SampledSlots.Add(slot)) return false;
        draw.BodyIndirect |= indirect;
        return true;
    }

    internal static void SkipPart() { if (_active is { } draw) draw.Skipped++; }
    internal static void Fault(Exception ex) { if (_active is { } draw) draw.Error = ex.GetType().Name; }

    internal static void SamplePart(int part, MeshDef mesh, in Matrix4x4 model, SkinDef? skin, ReadOnlySpan<Matrix4x4> bones)
    {
        var draw = _active;
        if (draw?.Target is not { } target || !SceneDb.Objects.Valid(draw.Follow)) return;
        DbId owner = SceneDb.PartObj[part];
        if (!SceneDb.Objects.Valid(owner)) return;
        int region = Region(owner, part, draw.Follow);
        if (region < 0) return;
        if (SceneDb.PartKindOf[part] is PartKind.Dangly or PartKind.AnimMesh ||
            (skin != null && (skin.Weights.Length != mesh.Positions.Length || skin.Bones.Length != mesh.Positions.Length)))
        { draw.Skipped++; return; }
        if (mesh.Indices.Length > Draw.VertexBudget - draw.Vertices)
        { draw.BudgetHit = true; return; }
        foreach (uint index in mesh.Indices)
            if (index >= mesh.Positions.Length) { draw.Skipped++; return; }
        int covered = 0;
        float minimum = float.PositiveInfinity;
        Vector3 closest = default;
        foreach (uint index in mesh.Indices)
        {
            // The index list excludes unused vertices and is the same list the batch uses.
            draw.Vertices++;
            Vector3 p = mesh.Positions[index];
            if (skin != null) p = skin.Skin((int)index, p, bones);
            Vector3 world = Vector3.Transform(p, model);
            float distance = target.Measure(world);
            if (!float.IsFinite(distance)) continue;
            covered++;
            if (distance < minimum) { minimum = distance; closest = world; }
        }
        draw.Covered[region] += covered;
        if (covered > 0 && (float.IsNaN(draw.Minimum[region]) || minimum < draw.Minimum[region]))
        {
            draw.Minimum[region] = minimum;
            draw.SamplePartId[region] = part;
            draw.SampleVertex[region] = closest;
        }
        draw.Parts[region]++;
    }

    private static int Region(DbId owner, int part, DbId follow)
    {
        if (owner != follow)
        {
            for (DbId child = owner; SceneDb.Objects.Valid(child);)
            {
                DbId parent = SceneDb.ObjAttachTo[child.Index];
                if (parent == follow)
                {
                    string? node = SceneDb.ObjAttachNode[child.Index];
                    if (node != null && node.StartsWith("rhand", StringComparison.OrdinalIgnoreCase)) return 3;
                    if (node != null && node.StartsWith("lhand", StringComparison.OrdinalIgnoreCase)) return 4;
                    if (node != null && node.StartsWith("lfoot", StringComparison.OrdinalIgnoreCase)) return 0;
                    if (node != null && node.StartsWith("rfoot", StringComparison.OrdinalIgnoreCase)) return 1;
                    if (node != null && node.StartsWith("torso", StringComparison.OrdinalIgnoreCase)) return 2;
                    return 5;
                }
                if (parent == child || !SceneDb.Objects.Valid(parent) ||
                    SceneDb.ObjRunRoot[parent.Index] != follow) break;
                child = parent;
            }
            return -1;
        }
        for (int depth = 0; depth < 48 && part >= 0 && SceneDb.PartObj[part] == follow; depth++)
        {
            string? node = SceneDb.NodeNameOf(part);
            if (node != null)
            {
                if (node.StartsWith("lfoot", StringComparison.OrdinalIgnoreCase)) return 0;
                if (node.StartsWith("rfoot", StringComparison.OrdinalIgnoreCase)) return 1;
                if (node.StartsWith("torso", StringComparison.OrdinalIgnoreCase)) return 2;
            }
            part = SceneDb.PartParent[part];
        }
        return -1;
    }

    internal static void Issued(bool indirect)
    {
        if (_active is { } draw)
        {
            if (indirect) draw.Indirect = true;
            else draw.Direct = true;
        }
    }

    internal static void Staged(float alpha, float dissolve)
    {
        if (_active is { } draw)
        { draw.Staged = true; draw.Alpha = alpha; draw.Dissolve = dissolve; }
    }

    internal sealed class Draw(Solve sample, DbId scene, DbId follow, Facade? target) : IDisposable
    {
        internal const int VertexBudget = 16384;
        internal readonly Solve Sample = sample;
        internal readonly DbId Follow = follow;
        internal readonly Facade? Target = target;
        private readonly long _started = Stopwatch.GetTimestamp();
        internal readonly float[] Minimum = [float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN];
        internal readonly int[] Covered = new int[6], Parts = new int[6], SamplePartId = [-1, -1, -1, -1, -1, -1];
        internal readonly Vector3[] SampleVertex = new Vector3[6];
        internal readonly System.Collections.Generic.HashSet<int> SampledSlots = new();
        internal float Root = float.NaN, Desired = float.NaN, Eye = float.NaN, NearMin = float.NaN, NearMax = float.NaN;
        internal Vector3 DrawEye = new(float.NaN);
        internal float Alpha = float.NaN, Dissolve = float.NaN;
        internal int Vertices, Skipped;
        internal bool BudgetHit, Staged, Direct, Indirect, BodyIndirect;
        internal string? Error;

        public void Dispose()
        {
            _active = null;
            int id = Target?.Part ?? -1;
            string Body(int i)
            {
                Vector3 p = SampleVertex[i];
                return FormattableString.Invariant($"{Parts[i]},{Covered[i]},{Minimum[i]:F4},{SamplePartId[i]},{p.X:F4},{p.Y:F4},{p.Z:F4}");
            }
            string issue = Direct ? "direct" : Indirect ? "indirect_gpu_unknown" : Staged ? "staged_only" : "unstaged";
            Sample.Log.Info(FormattableString.Invariant($"[wcs-frame] frame={Sample.Frame} tick={Sample.Tick} scene={scene.Value} camera={Sample.Camera.Value} follow={Follow.Value} part={id} status={Error ?? (id >= 0 ? "sample" : "facade_unverified")} root={Sample.Root} desired={Sample.Desired} eye={Sample.Eye} draw_eye={DrawEye} clearance={Root:F4},{Desired:F4},{Eye:F4} near={NearMin:F4},{NearMax:F4} issue={issue} alpha={Alpha:F4} dissolve={Dissolve:F4} lfoot={Body(0)} rfoot={Body(1)} torso={Body(2)} rhand={Body(3)} lhand={Body(4)} other={Body(5)} body_indirect={BodyIndirect} vertices={Vertices} skipped_parts={Skipped} budget_hit={BudgetHit} world_scope_us={(Stopwatch.GetTimestamp() - _started) * 1_000_000d / Stopwatch.Frequency:F1}"));
        }
    }

    internal sealed class Facade(DbId scene, DbId owner, int part, MeshDef mesh, Matrix4x4 world, FiniteWallFace[] faces)
    {
        internal readonly int Part = part;
#if CX_CLEARANCE_PREVIEW
        internal DbId Owner => owner;
#endif
        internal readonly FiniteWallFace[] Faces = faces;

        internal bool Matches(DbId s) => s == scene && SceneDb.Objects.Valid(owner) && SceneDb.ObjScene[owner.Index] == s &&
            SceneDb.Parts.LiveAt(Part) && SceneDb.PartObj[Part] == owner &&
            SceneDb.PartMeshDef[Part] == mesh && SceneDb.PartWorld[Part] == world;

        internal float Measure(Vector3 p)
        {
            float best = float.NaN;
            foreach (var face in Faces)
            {
                if (!face.Covers(p)) continue;
                float d = face.Distance(p);
                if (float.IsNaN(best) || Math.Abs(d) < Math.Abs(best)) best = d;
            }
            return best;
        }

        internal void Describe(ExtenderLog log, long frame)
        {
            for (int i = 0; i < Faces.Length; i++)
            {
                var face = Faces[i];
                log.Info(FormattableString.Invariant($"[wcs-facade] frame={frame} scene={scene.Value} owner={owner.Value} part={Part} model=tcn01_c02_01 source_node=Line131 draw_node={SceneDb.NodeNameOf(Part)} sample={i} a={face.A} b={face.B} c={face.C} normal={face.Normal}"));
            }
        }

        internal static Facade? Find(DbId scene)
        {
            for (int t = 1; t < SceneDb.Tiles.High; t++)
            {
                if (!SceneDb.Tiles.LiveAt(t) || SceneDb.TileScene[t] != scene ||
                    SceneDb.TileGridX[t] != 14 || SceneDb.TileGridY[t] != 4 || SceneDb.TileOrient[t] != 3 ||
                    Vector3.DistanceSquared(SceneDb.TilePos[t], new(145, 45, 4)) > .000001f ||
                    SceneDb.TileModel[t] is not { } model ||
                    !string.Equals(model.Name, "tcn01_c02_01", StringComparison.OrdinalIgnoreCase)) continue;
                DbId owner = SceneDb.TileObj[t];
                if (!SceneDb.Objects.Valid(owner)) continue;
                int node = model.Find("Line131");
                if (node < 0 || model.Nodes[node].Mesh is not { } authored) return null;
                int head = node, offset = 0, length = authored.Indices.Length;
                MeshDef expected = authored;
                if (TileBuild.HasPlan(model))
                    FindMergedRange(TileBuild.Plan(model), model, node, ref head, ref offset, ref expected);
                int first = SceneDb.ObjPartFirst[owner.Index], count = SceneDb.ObjPartCount[owner.Index];
                for (int p = first; p < first + count; p++)
                {
                    if (!SceneDb.Parts.LiveAt(p) || SceneDb.PartObj[p] != owner ||
                        SceneDb.PartModel[p] != model || SceneDb.PartNode[p] != head) continue;
                    var mesh = SceneDb.PartMeshDef[p];
                    if (mesh == null || mesh.WalkMesh ||
                        mesh.Indices != expected.Indices || mesh.Positions != expected.Positions ||
                        length > 12288 || offset > mesh.Indices.Length - length) return null;
                    var world = SceneDb.PartWorld[p];
                    var selected = SelectFaces(mesh, world, offset, length);
                    return selected == null ? null : new Facade(scene, owner, p, mesh, world, selected);
                }
            }
            return null;
        }

        private static void FindMergedRange(TileBuild.MergePlan plan, ModelDef model, int source,
            ref int head, ref int offset, ref MeshDef mesh)
        {
            for (int bucket = 0; bucket < plan.Members.Length; bucket++)
            {
                int firstIndex = 0;
                foreach (int member in plan.Members[bucket])
                {
                    if (member == source)
                    {
                        head = plan.Members[bucket][0];
                        offset = firstIndex;
                        mesh = plan.Meshes[bucket];
                        return;
                    }
                    firstIndex += model.Nodes[member].Mesh!.Indices.Length;
                }
            }
        }

        private static FiniteWallFace[]? SelectFaces(MeshDef mesh, in Matrix4x4 world, int offset, int length)
        {
            var selected = new System.Collections.Generic.List<FiniteWallFace>();
            for (int f = offset; f + 2 < offset + length; f += 3)
            {
                uint ia = mesh.Indices[f], ib = mesh.Indices[f + 1], ic = mesh.Indices[f + 2];
                if (ia >= mesh.Positions.Length || ib >= mesh.Positions.Length || ic >= mesh.Positions.Length)
                    return null;
                Vector3 a = Vector3.Transform(mesh.Positions[ia], world);
                Vector3 b = Vector3.Transform(mesh.Positions[ib], world);
                Vector3 c = Vector3.Transform(mesh.Positions[ic], world);
                Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
                if (min.X > 143.3f || max.X < 139.9f || min.Y < 43.9f || max.Y > 44.1f ||
                    min.Z > 6.6f || max.Z < 4.1f ||
                    !FiniteWallFace.TryCreate(a, b, c, out var face) || face.Normal.Y < .95f) continue;
                if (selected.Count == 32) return null;
                selected.Add(face);
            }
            return selected.Count == 0 ? null : selected.ToArray();
        }
    }
}
#endif
