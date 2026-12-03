#if CX_CONTACT_CAPTURE
using System;
using System.Diagnostics;
using System.Numerics;
using CX.Framework;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class HitTestCheck
{
    private const int RuntimeSamples=24;
    // Off-game Release/JIT benchmark. No timings are acceptance thresholds
    // on a shared CI runner. Includes thread-local managed allocations only.
    private static void RuntimeMeasure(ExtenderLog log,int walls,string phase,Action run)
    {
        for(int i=0;i<3;i++) run();
        var times=new double[RuntimeSamples]; var bytes=new long[RuntimeSamples];
        int overTime=0,overBytes=0;
        for(int i=0;i<times.Length;i++)
        {
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            long begin=Stopwatch.GetTimestamp();
            run();
            times[i]=Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
            bytes[i]=GC.GetAllocatedBytesForCurrentThread()-allocated;
            if (times[i]>1) overTime++;
            if (bytes[i]>65536) overBytes++;
        }
        Array.Sort(times); Array.Sort(bytes);
        int mid=times.Length/2, p95=(int)Math.Ceiling(.95*times.Length)-1;
        log.Info(FormattableString.Invariant(
            $"EFP_RUNTIME_BENCH walls={walls} phase={phase} n={times.Length} p50_ms={(times[mid-1]+times[mid])/2:F6} p95_ms={times[p95]:F6} max_ms={times[^1]:F6} p50_bytes={(bytes[mid-1]+bytes[mid])/2} p95_bytes={bytes[p95]} max_bytes={bytes[^1]} over_1ms={overTime} over_64KiB={overBytes}"));
    }

    private static bool CameraRuntimeCoverage(ExtenderLog log)
    {
        foreach(int walls in new[]{32,256,1024})
        {
            var w=Fixture.Build(); DbId cam=default;
            nint oldFacade=SceneDb.ObjFacade[w.Creature.Index];
            try
            {
                for(int i=0;i<walls;i++)
                    Fixture.CameraWall(w.Scene,new(600+2*(i%32),2*(i/32),1),true);
                cam=DbCamera.Create(default);
                if (cam.IsNull) return Fail(log,"runtime camera allocation");
                SceneDb.CamFacade[cam.Index]=4; SceneDb.CamScene[cam.Index]=w.Scene;
                SceneDb.CamFollow[cam.Index]=w.Creature; SceneDb.ObjFacade[w.Creature.Index]=5;
                var eye=new Vector3(600,0,1);
                var lo=eye-new Vector3(1); var hi=eye+new Vector3(1);
                var obs=new CameraObservation(w.Scene.Value,w.Creature.Value,cam.Value,4,100);
                var id=new CameraNativeIdentity(obs,1,2,3,4,5,6,7,Vector3.Zero);
                var lens=Matrix4x4.CreatePerspectiveFieldOfView(1,1,.1f,100);
                var gl=Matrix4x4.Identity; gl.M33=2; gl.M43=-1; lens*=gl;
                var sample=new CameraProjectionSample(eye,Matrix4x4.CreateTranslation(-eye),lens);
                var req=new CameraReferenceRequest(obs,sample,sample,0);
                var pipeline=new CameraIntegratedReference(37);
                Func<CameraNativeIdentity> frozen=()=>id;
                var scan=CameraDrawReference.ScanObstacles(w.Scene,lo,hi);
                if (scan.Triangles.Length!=12) return Fail(log,"runtime geometry fixture");
                RuntimeMeasure(log,walls,"scan",()=>
                {
                    if (CameraDrawReference.ScanObstacles(w.Scene,lo,hi).Triangles.Length!=12)
                        throw new InvalidOperationException("runtime scan changed");
                });
                RuntimeMeasure(log,walls,"inventory",()=>
                {
                    if (CameraSceneInventory.Audit(w.Scene).Rows.Length<walls)
                        throw new InvalidOperationException("runtime inventory changed");
                });
                RuntimeMeasure(log,walls,"integrated_frozen",()=>
                {
                    var r=pipeline.Review(req,lo,hi,frozen);
                    if (r.Decision.Kind!=CameraReferenceKind.GeometryUnknown || r.Count!=12)
                        throw new InvalidOperationException("runtime reference changed");
                });
                // Real monotonic clock, but still synthetic native identity.
                // Includes request stamp-to-final-recapture expiry; no sleeps.
                var clockPipeline=new CameraIntegratedReference(38);
                int refused=0,unknown=0,expired=0;
                CameraNativeIdentity Read()=>id with
                    { Observation=obs with { Tick=Environment.TickCount64 } };
                RuntimeMeasure(log,walls,"integrated_clock",()=>
                {
                    var begin=Read();
                    var r=clockPipeline.Review(req with { Observation=begin.Observation },lo,hi,Read);
                    if (r.Decision.Kind==CameraReferenceKind.Refused) refused++;
                    else if (r.Decision.Kind==CameraReferenceKind.GeometryUnknown) unknown++;
                    else throw new InvalidOperationException("runtime clock unexpected result");
                    if (Read().Observation.Tick!=begin.Observation.Tick) expired++;
                });
                log.Info($"EFP_RUNTIME_CLOCK walls={walls} calls={refused+unknown} refused={refused} unknown={unknown} elapsed_tick_changed={expired} includes_3_warmups=true");
                // Complete synthetic geometry is exercised separately: the
                // actual integrated pipeline short-circuits on world gaps.
                var triangles=new MotionTriangle[walls];
                for(int i=0;i<walls;i++)
                {
                    float x=3+i;
                    triangles[i]=new(new(x,-1,-1),new(x,1,-1),new(x,0,1));
                }
                var rev=new GeometryRevision(39,w.Scene.Value,1);
                var snap=CameraGeometrySnapshot.Create(rev,100,101,new(-10),new(walls+10),
                    triangles,GeometryGap.None);
                if (snap==null) return Fail(log,"runtime sweep fixture");
                RuntimeMeasure(log,walls,"complete_synthetic_sweep",()=>
                {
                    if (snap.Sweep(rev,100,100,Vector3.Zero,Vector3.UnitX,.1).Kind!=GeometrySweepKind.Clear)
                        throw new InvalidOperationException("runtime synthetic sweep changed");
                });
            }
            finally
            {
                if (SceneDb.Cameras.Valid(cam))
                {
                    SceneDb.CamFacade[cam.Index]=0; SceneDb.CamFollow[cam.Index]=default;
                    DbCamera.Destroy(cam);
                }
                SceneDb.ObjFacade[w.Creature.Index]=oldFacade;
                Fixture.Tear();
            }
        }
        log.Info("EFP_RUNTIME_PROFILE_SELFCHECK_PASS (3 scene sizes, 5 phases, 24 measured samples each, no native authorization)");
        return true;
    }
}
#endif
