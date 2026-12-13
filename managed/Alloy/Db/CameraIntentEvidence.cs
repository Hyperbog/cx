#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Engine;
using CX.Services.Camera;

namespace CX.Alloy.Db;

// Values only. This is the legacy producer's completed write, not a
// movement command, future eye interval, or collision certificate.
internal readonly record struct CameraIntentValue(long Epoch,long Frame,uint Actor,uint Area,
    DbId Scene,DbId Camera,DbId Body,Vector3 Root,Vector3 BodyRoot,Vector3 Eye,Quaternion Rotation,float Fovy)
{
    private static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    internal bool Valid=>Epoch>0&&Frame>=0&&Actor!=0&&Area!=0&&!Scene.IsNull&&!Camera.IsNull&&!Body.IsNull&&
        Finite(Root)&&Finite(BodyRoot)&&Finite(Eye)&&float.IsFinite(Rotation.LengthSquared())&&
        Rotation.LengthSquared()>0&&Fovy>0&&Fovy<180;
    internal bool MatchesView(in RenderSnapshot.ViewRec v)=>Valid&&v.World&&v.Perspective&&
        v.Scene==Scene&&v.Camera==Camera&&v.CamPos==Eye&&v.CamRot==Rotation&&v.Fovy==Fovy;
    // Owner thread only. Full generation handles, not indices.
    internal bool MatchesDb()=>Valid&&SceneDb.Scenes.Valid(Scene)&&SceneDb.SceneIsWorld[Scene.Index]&&
        SceneDb.Cameras.Valid(Camera)&&SceneDb.Objects.Valid(Body)&&
        SceneDb.CamScene[Camera.Index]==Scene&&SceneDb.CamFollow[Camera.Index]==Body&&
        SceneDb.ObjScene[Body.Index]==Scene&&SceneDb.ObjPos[Body.Index]==BodyRoot&&
        DbCamera.PosOf(Camera)==Eye&&DbCamera.RotOf(Camera)==Rotation&&DbCamera.ViewAngleOf(Camera)==Fovy;
    internal bool MatchesNative(uint actor,uint area,uint scene,Vector3 root)=>
        Valid&&Actor==actor&&Area==area&&Scene.Value==scene&&Root==root;
    internal bool NativeAtFold()
    {
        if(!MatchesDb())return false;
        var player=CameraService.PlayerCreature();
        var scope=JumpTerrainRules.Scope(CameraService.Module(),player);
        return player!=0&&scope.Area!=0&&MatchesNative(new CNWCObject(player).Id,
            new CNWCArea(scope.Area).Id,scope.Scene,new CNWCObject(player).Position);
    }
    internal static CameraIntentValue Capture(long epoch,long frame,nint player,DbId camera,DbId body,
        Vector3 root,Vector3 eye,Quaternion rotation,float fovy)
    {
        if(player==0||!SceneDb.Cameras.Valid(camera)||!SceneDb.Objects.Valid(body))return default;
        var scope=JumpTerrainRules.Scope(CameraService.Module(),player);
        if(scope.Area==0||scope.Scene==0)return default;
        var v=new CameraIntentValue(epoch,frame,new CNWCObject(player).Id,new CNWCArea(scope.Area).Id,
            new DbId(scope.Scene),camera,body,root,SceneDb.ObjPos[body.Index],eye,rotation,fovy);
        return v.MatchesDb()?v:default;
    }
}

internal enum CameraIntentGap { Missing,Observed,Ambiguous,Scope,View,Mutation }
internal readonly record struct CameraIntentReceipt(CameraIntentValue Value,CameraIntentGap Status)
{
    internal bool Associated=>Value.Valid&&Status==CameraIntentGap.Observed;
    internal bool GeometryAuthority=>false;
    internal bool EnforcementEnabled=>false;
}
internal struct CameraIntentObservation
{
    private int _attempts;
    private bool _recorded;
    internal CameraIntentReceipt Receipt { get; private set; }
    internal void Begin()
    {
        if(_attempts==0)_attempts=1;
        else { _attempts=2; Receipt=Receipt with { Status=CameraIntentGap.Ambiguous }; }
    }
    internal void Record(CameraIntentValue v,long epoch,long frame)
    {
        if(_attempts!=1||_recorded)
        {Receipt=Receipt with { Status=CameraIntentGap.Ambiguous };return;}
        _recorded=true;
        Receipt=new(v,v.Valid&&v.Epoch==epoch&&v.Frame==frame?CameraIntentGap.Observed:CameraIntentGap.Scope);
    }
    internal void Check(bool ok,CameraIntentGap gap)
    { if(Receipt.Associated&&!ok)Receipt=Receipt with { Status=gap }; }
}
#endif
