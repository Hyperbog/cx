using System;
using CX.Alloy.Db;
#if CX_CAMERA_MOTION_REVIEW
using CX.Framework;
using CX.Services.Camera;
using CX.Services.WorldCollision;
#endif

// Exercise the actual compiled startup type, not a copied policy fixture.
#if CX_CAMERA_MOTION_REVIEW
if (args.Length == 1 && args[0] is "--startup-knobs=default" or "--startup-knobs=enabled")
{
    bool enabled=args[0]=="--startup-knobs=enabled";
    string raw=enabled?"1":"0";
    // A fresh process for each case; no user's file read or written.
    if(enabled)Settings.Read($"efpmove.hoststop={raw}\nefpmove.wallstop={raw}\nefpmove.hostwall={raw}\nefpmove.hostreconcile={raw}\ncbms.enabled={raw}\n");
    // Reproduce the real startup entry: CameraKnobs.Declare accesses
    // EmbeddedHostDriveTrace before its service Initialize runs.
    CameraKnobs.Declare();
    CameraKnobs.Declare();
    var group=EmbeddedHostDriveTrace.ReleaseMovementGroup;
    var knobs=new[]{EmbeddedHostDriveTrace.ReleaseStop,EmbeddedHostDriveTrace.ReleaseWallStop,
        EmbeddedHostDriveTrace.Rc3HostWall,EmbeddedHostDriveTrace.Rc3Reconcile};
    foreach(var k in knobs)
    {
        if(k==null||!ReferenceEquals(k.Group,group)||!ReferenceEquals(KnobGroup.Find(k.Key),k)||
            k.Default||k.Boot!=enabled||k.V!=enabled||k.Effect!=Effect.Restart)
            throw new InvalidOperationException("RC3 startup knob binding failed");
    }
    int groups=0;
    foreach(var g in KnobGroup.All)if(g.Name=="efpmove")groups++;
    if(groups!=1||group.Knobs.Count!=5||EmbeddedHostDriveTrace.DetailedGeometryReview.Boot||
        EmbeddedHostDriveTrace.CbmsEnabled.Boot!=enabled||EmbeddedHostDriveTrace.CbmsEnabled.Default)
        throw new InvalidOperationException("RC3 startup group identity/defaults failed");
    Console.WriteLine($"WCS_RC3_STARTUP_KNOBS_PASS enabled={enabled}");
    return;
}
#endif
if(args.Length!=0)throw new InvalidOperationException("Unknown or unavailable world-check mode");
if (!HitTestCheck.RunCameraGeometryReview())
    throw new InvalidOperationException("WCS full scene geometry integration failed");
Console.WriteLine("WCS_FULL_SCENE_REVIEW_PASS");
