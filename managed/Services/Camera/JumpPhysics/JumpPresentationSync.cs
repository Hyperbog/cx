using System;
using System.Numerics;
using CX.Alloy.Db;
using CX.Alloy.Seam;
using CX.Engine;
using CX.Services.Anim;

namespace CX.Services.Camera;

/// <summary>Reconcile the validated native jump write with Alloy's placement
/// mirror, then compose the existing pose. Never advance an animation clock,
/// write a bone, change the camera, or add displacement to an existing pose.</summary>
internal static class JumpPresentationSync
{
    private const float PositionToleranceSquared = 0.0001f; // 1 cm

    private static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    private static bool Near(Vector3 a, Vector3 b) =>
        Finite(a) && Finite(b) && Vector3.DistanceSquared(a, b) <= PositionToleranceSquared;

    private static bool Resolve(IntPtr player, out DbId obj, out nint shell, out int root)
    {
        obj = default; shell = 0; root = -1;
        if (!PoseRig.Db || player == IntPtr.Zero || CameraService.PlayerCreature()!=player) return false;
        IntPtr body = PoseService.GobOf(player);
        if (body == IntPtr.Zero) return false;
        shell = Facade.GobBlock(body);
        if (shell == 0) return false;
        obj = Facade.ObjectId(body);
        if (!SceneDb.Objects.Valid(obj) || Facade.ObjectShell(obj) != shell) return false;
        int i = obj.Index;
        var scene=SceneDb.ObjScene[i];
        if (!SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index]||scene!=DbScene.World()||
            !SceneDb.ObjAttachTo[i].IsNull || SceneDb.ObjPartCount[i] <= 0) return false;
        root = SceneDb.ObjPartFirst[i];
        return (uint)root < (uint)SceneDb.MaxParts && SceneDb.Parts.LiveAt(root)
            && SceneDb.PartObj[root].Value == obj.Value;
    }

    private static void Record(string kind, DbId obj, int root, Vector3 actor, Vector3 shellPos)
    {
        if (!JumpTimingTrace.Active) return;
        DbAnim.PoseWorld(root, out Vector3 rootWorld, out _);
        JumpTimingTrace.Mark(kind, actor, shellPos, SceneDb.ObjPos[obj.Index],
            x: SceneDb.ObjWorld[obj.Index].M43, y: rootWorld.Z, z: SceneDb.PartPos[root].Z);
    }

    // Called only after the existing native write, including its landing and
    // walk-bridge writes. The engine's actual result, not the requested height,
    // is authoritative. If the shell hasn't accepted it, leave it alone.
    internal static void AfterWrite(IntPtr player, Vector3 target)
    {
        if (!Resolve(player, out DbId obj, out nint shell, out int root)) return;
        Vector3 actor = new CNWCObject(player).Position;
        Vector3 shellPos = Facade.ShellPos(shell);
        Record("sync_before", obj, root, actor, shellPos);
        if (!Near(actor, target) || !Near(shellPos, actor) || !Finite(SceneDb.ObjPos[obj.Index]))
        {
            JumpTimingTrace.Mark("sync_refuse", actor, shellPos, target);
            return;
        }
        Compose(obj,shellPos);

        Record("sync_after", obj, root, actor, shellPos);
    }


    private static void Compose(DbId obj,Vector3 shellPos)
    {
        if(SceneDb.ObjPos[obj.Index]!=shellPos)
        {
            SceneDb.ObjPos[obj.Index]=shellPos;
            SceneDb.Touch(obj,Dirty.Xform);
        }
        _=DbAnim.ObjectWorld(obj);
    }

    // The camera uses the same composed world placement as the visible body.
    // Retry only an already accepted shell placement; never advance a second
    // physics/animation clock, write a shell position or predict actor motion.
    internal static bool TryCameraAnchor(IntPtr player,Vector3 actor,out Vector3 anchor)
    {
        anchor=default;
        if(!Resolve(player,out DbId obj,out nint shell,out int root))return false;
        Vector3 shellPos=Facade.ShellPos(shell);
        if(!Finite(actor)||!Finite(shellPos)||!Finite(SceneDb.ObjPos[obj.Index]))return false;
        if(JumpPositionService.AirborneFor(player)&&Near(actor,shellPos))Compose(obj,shellPos);
        else _=DbAnim.ObjectWorld(obj);
        if(!Resolve(player,out var current,out var currentShell,out var currentRoot)||
            current!=obj||currentShell!=shell||currentRoot!=root||
            new CNWCObject(player).Position!=actor)return false;
        var composed=SceneDb.ObjWorld[obj.Index].Translation;
        if(!Finite(composed)||Vector3.DistanceSquared(composed,actor)>4f)return false;
        anchor=composed;
        if(JumpTimingTrace.Active)Record(Near(actor,composed)?"shared_anchor":"shared_anchor_model_lag",
            obj,root,actor,shellPos);
        return true;
    }

    // Observer at the subsequent world-camera solve. Deliberately does not
    // compose: distinguish a later overwrite from authored local root motion.
    internal static void ObserveCamera(IntPtr player, Vector3 actor)
    {
        if (!JumpTimingTrace.Active || !Resolve(player, out DbId obj, out nint shell, out int root)) return;
        Record("sync_camera", obj, root, actor, Facade.ShellPos(shell));
    }
}
