#if CX_WALL_CAPTURE
using System.Numerics;
using CX.Alloy.Db;
using CX.Framework;

namespace CX.Services.Camera;

// Fixed exterior sightline through the repeatable contact on Peninsula tile (14,4).
// Sample render triangles independently of the mouse-picking and walkmesh flags.
internal static class PeninsulaWallTrace
{
    private static long _frame, _end;
    private static DbId _camera, _owner;
    private static int _part = -1, _face;
    private static Vector3 _actor, _desired, _eye;
    private static ExtenderLog? _log;
    private static bool _done;

    internal static void Solve(ExtenderLog log, DbId camera, Vector3 actor, Vector3 desired, Vector3 eye)
    {
        if (_done || Math.Abs(actor.X - 141.72f) > 2 || Math.Abs(actor.Y - 44.1f) > 2 ||
            Math.Abs(actor.Z - 4.2f) > .6f) return;
        _log = log;
        _camera = camera;
        _frame = RenderSnapshot.FrameSeq;
        _actor = actor;
        _desired = desired;
        _eye = eye;
    }

    internal static void Publish(RenderSnapshot.Frame frame)
    {
        if (_done || _log == null) return;
        try
        {
            if (_end != 0 && Environment.TickCount64 >= _end)
            {
                _log.Always("[walltrace] end");
                _done = true;
                return;
            }
            if (frame.Index != _frame) return;
            for (int i = 0; i < frame.ViewCount; i++)
            {
                ref var v = ref frame.Views[i];
                if (!v.World || !v.Perspective || v.Camera != _camera) continue;
                if (_end == 0)
                {
                    _end = Environment.TickCount64 + 20000;
                    _log.Always("[walltrace] begin; automatic 20 second capture");
                    Acquire(v.Scene, v.CamPos.Z);
                }
                if (_part < 0 || !SceneDb.Objects.Valid(_owner) ||
                    SceneDb.ObjScene[_owner.Index] != v.Scene || SceneDb.PartObj[_part] != _owner) return;
                var mesh = SceneDb.PartModel[_part]?.Nodes[SceneDb.PartNode[_part]].Mesh;
                if (mesh == null || (uint)_face >= mesh.Faces.Length) return;
                var f = mesh.Faces[_face];
                var world = SceneDb.PartWorld[_part];
                Vector3 a = Vector3.Transform(mesh.Positions[f.V0], world);
                Vector3 b = Vector3.Transform(mesh.Positions[f.V1], world);
                Vector3 c = Vector3.Transform(mesh.Positions[f.V2], world);
                Vector3 normal = Vector3.Normalize(Vector3.Cross(b-a,c-a));
                if (normal.Y < 0) normal = -normal;
                float Distance(Vector3 p) => Vector3.Dot(p-a, normal);
                if (!Matrix4x4.Invert(v.View * v.Proj, out var inverse)) return;
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                for (int j = 0; j < 4; j++)
                {
                    var h = Vector4.Transform(new Vector4((j & 1)*2-1, (j >> 1)*2-1, -1, 1), inverse);
                    float d = Distance(new Vector3(h.X,h.Y,h.Z)/h.W);
                    min = Math.Min(min,d);
                    max = Math.Max(max,d);
                }
                _log.Info(FormattableString.Invariant($"[walltrace] frame={frame.Index} part={_part} face={_face} actor={_actor} desired={_desired} eye={_eye} drawEye={v.CamPos} rootPlane={Distance(_actor):F4} eyePlane={Distance(v.CamPos):F4} nearMin={min:F4} nearMax={max:F4} enabled={SceneDb.PartEnabled[_part]} visible={SceneDb.ObjVisible[_owner.Index]} slot={SceneDb.PartSlot[_part]} fade={SceneDb.PartFade[_part]} alpha={SceneDb.PartAlpha[_part]} dissolve={SceneDb.PartDissolve[_part]}"));
                return;
            }
        }
        catch (Exception ex) { _done = true; _log.Always("[walltrace] stopped: " + ex.Message); }
    }

    private static void Acquire(DbId scene, float z)
    {
        Vector3 start = new(141.72f,46.65f,z), end = new(141.72f,42f,z);
        for (int t = 1; t < SceneDb.Tiles.High; t++)
        {
            if (!SceneDb.Tiles.LiveAt(t) || SceneDb.TileScene[t] != scene ||
                SceneDb.TileGridX[t] != 14 || SceneDb.TileGridY[t] != 4) continue;
            var obj = SceneDb.TileObj[t];
            if (!SceneDb.Objects.Valid(obj)) continue;
            int first = SceneDb.ObjPartFirst[obj.Index];
            for (int p = first; p < first + SceneDb.ObjPartCount[obj.Index]; p++)
            {
                var model = SceneDb.PartModel[p];
                if (model == null || (uint)SceneDb.PartNode[p] >= model.Nodes.Length) continue;
                var node = model.Nodes[SceneDb.PartNode[p]];
                if (node.Mesh is not { Render: true } mesh || node.Aabb != null ||
                    !Matrix4x4.Invert(SceneDb.PartWorld[p], out var inv)) continue;
                Vector3 to = Vector3.Transform(end, inv);
                int face = MeshBvh.CastMesh(mesh,Vector3.Transform(start,inv),ref to,1,HitQuery.All,out _);
                if (face < 0) continue;
                end = Vector3.Transform(to,SceneDb.PartWorld[p]);
                _owner=obj; _part=p; _face=face;
            }
        }
        _log!.Always($"[walltrace] target part={_part} face={_face} hit={end} beamStart={start}");
    }
}
#endif
