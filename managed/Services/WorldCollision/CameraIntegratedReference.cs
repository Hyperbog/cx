#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Alloy.Db;

namespace CX.Services.WorldCollision;

internal readonly record struct CameraIntegratedReview(CameraReferenceDecision Decision,
    GeometryGap Gaps,int Count);

// Cold synchronous reference adapter. No camera sink, native write, reusable
// lease or automatic frame hook. The reader and scan run on the owner thread.
// Even identical before/after reads cannot prove absence of intervening mutation.
internal sealed class CameraIntegratedReference
{
    private readonly CameraReferenceLifetime _lifetime;
    private readonly int _thread=Environment.CurrentManagedThreadId;
    private bool _busy;

    internal CameraIntegratedReference(ulong session) => _lifetime=new(session);

    private static CameraIntegratedReview Refuse(GeometryGap gaps=GeometryGap.SceneInventory,int count=0)
        => new(new(CameraReferenceKind.Refused,default,GeometrySweepReason.Stale),gaps,count);

    // Table-wide clocks intentionally also refuse unrelated marked changes.
    // They are supplementary: unmarked writes require value recapture.
    private static (long Objects,long Parts,long Scenes,long Cameras,long Tiles) MutationStamp()
        => (SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,
            SceneDb.Scenes.MarkClock,SceneDb.Cameras.MarkClock,SceneDb.Tiles.MarkClock);

    // The caller supplies the candidate path; native renderer projection and
    // actual interpolation have not been attested by this reader.
    internal CameraIntegratedReview ReviewNative(CameraReferenceRequest request,Vector3 lo,Vector3 hi)
        => Review(request,lo,hi,CameraNativeIdentityReader.Read);

    // Fixture seam: synthetic native values, real scene tables and real scan.
    // No injection of triangles, gaps or positive collision decisions.
    internal CameraIntegratedReview Review(CameraReferenceRequest request,Vector3 lo,Vector3 hi,
        Func<CameraNativeIdentity> read)
    {
        if (Environment.CurrentManagedThreadId!=_thread || _busy) return Refuse();
        _busy=true;
        try
        {
            _lifetime.Invalidate();
            var start=read();
            if (!CameraNativeIdentityReader.MatchesDatabase(start)) return Refuse();
            var ticket=_lifetime.Begin(start,request);
            if (ticket==default) return Refuse();
            var scan=CameraDrawReference.ScanObstacles(new DbId(start.Observation.Scene),lo,hi);
            var inventory=CameraSceneInventory.Audit(new DbId(start.Observation.Scene));
            var gaps=scan.Gaps|inventory.Gaps;
            var stamp=MutationStamp();
            var triangles=new MotionTriangle[scan.Triangles.Length];
            for(int i=0;i<triangles.Length;i++) triangles[i]=scan.Triangles[i].Triangle;
            // Never substitute ScanGaps (local enumeration) for Gaps (world).
            var current=read();
            if (!CameraNativeIdentityReader.MatchesDatabase(current) ||
                !_lifetime.Finish(ticket,current,lo,hi,triangles,gaps))
                return Refuse(gaps,triangles.Length);
            current=read();
            if (!CameraNativeIdentityReader.MatchesDatabase(current))
                return Refuse(gaps,triangles.Length);
            var decision=_lifetime.Review(ticket,current,request);
            var final=read();
            if (final!=start || !CameraNativeIdentityReader.MatchesDatabase(final))
                return Refuse(gaps,triangles.Length);
            var recapture=CameraDrawReference.ScanObstacles(new DbId(start.Observation.Scene),lo,hi);
            var finalInventory=CameraSceneInventory.Audit(new DbId(start.Observation.Scene));
            if (MutationStamp()!=stamp || !inventory.SameObservation(finalInventory) ||
                !scan.SameObservedGeometry(recapture) ||
                !CameraNativeIdentityReader.MatchesDatabase(final))
                return Refuse(gaps|recapture.Gaps|finalInventory.Gaps|GeometryGap.Dynamic|GeometryGap.Transform,
                    triangles.Length);
            // Recapture can itself cross a tick or frame boundary. Re-read
            // AFTER it; the preceding identity is not a final observation.
            if (read()!=start || MutationStamp()!=stamp ||
                !CameraNativeIdentityReader.MatchesDatabase(start))
                return Refuse(gaps,triangles.Length);
            // Defense in depth: this collector is not a certified inventory.
            if (decision.Kind==CameraReferenceKind.ClearReference)
                return new(new(CameraReferenceKind.GeometryUnknown,ticket,GeometrySweepReason.Incomplete),
                    gaps|GeometryGap.SceneInventory,triangles.Length);
            return new(decision,gaps,triangles.Length);
        }
        finally { _lifetime.Invalidate(); _busy=false; }
    }
}
#endif
