#if CX_CONTACT_CAPTURE
using System;
using CX.Alloy.Db;
using CX.Alloy.Seam;
using CX.Engine;
using CX.Services.Anim;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

// Cold read-only adapter, not wired into the camera publication path.
// Invoke only on the engine game thread with initialized engine layout.
// A fresh read is required at every stage; equality is not a mutation fence.
internal static class CameraNativeIdentityReader
{
    internal static CameraNativeIdentity Read()
    {
        nint module=CameraService.Module(),player=CameraService.PlayerCreature();
        var scope=JumpTerrainRules.Scope(module,player);
        if (scope.Area==0 || scope.Scene==0 || !PoseRig.Db) return default;
        var mod=new CNWCModule(module);
        nint camera=mod.Camera.Ptr,body=PoseService.GobOf(player);
        if (camera==0 || body==0) return default;
        var cam=Facade.CameraId(camera);
        var obj=PoseRig.Obj(body);
        var scene=new DbId(scope.Scene);
        var actor=new CNWCObject(player);
        var observation=new CameraObservation(scene.Value,obj.Value,cam.Value,
            RenderSnapshot.FrameSeq,Environment.TickCount64);
        var identity=new CameraNativeIdentity(observation,module,scope.Area,player,camera,body,
            new CNWCArea(scope.Area).Id,actor.Id,actor.Position);
        return MatchesDatabase(identity) ? identity : default;
    }

    // No pointer dereference here. Full generation-bearing handles, scene
    // membership and facade equality are checked against the actual tables.
    internal static bool MatchesDatabase(CameraNativeIdentity identity)
    {
        if (!identity.Valid) return false;
        var o=identity.Observation;
        var cam=new DbId(o.Camera); var obj=new DbId(o.Actor); var scene=new DbId(o.Scene);
        return SceneDb.Cameras.Valid(cam) && SceneDb.Objects.Valid(obj) &&
            SceneDb.Scenes.Valid(scene) && SceneDb.SceneIsWorld[scene.Index] &&
            SceneDb.CamFacade[cam.Index]==identity.Camera &&
            SceneDb.ObjFacade[obj.Index]==identity.Body &&
            SceneDb.CamScene[cam.Index]==scene && SceneDb.CamFollow[cam.Index]==obj &&
            SceneDb.ObjScene[obj.Index]==scene;
    }
}
#endif
