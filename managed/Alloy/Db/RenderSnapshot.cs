using System;
using System.Numerics;
using System.Threading;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Alloy.Db;

/// <summary>ONE frame as it crosses from the game thread to the renderer (ADR 0028 section 5): the view list
/// by value, plus the dirty sets folded into the renderer's copies. Two snapshots ping-pong, so nothing
/// allocates per frame. Record tables are NOT copied -- the renderer reads <see cref="SceneDb"/> directly,
/// and the publish waits until the renderer releases N-1, so one frame of column writes is in flight at most.</summary>
public static class RenderSnapshot
{
    /// <summary>Views one frame may carry -- <see cref="DbFeed.MaxViews"/> exactly, spelled once so the
    /// recording and crossing sides cannot disagree. A main-menu frame issues ~6 panel views; an in-game frame
    /// is the world view plus the open panels plus the two post-NUI overlays. Over the cap the view is DROPPED
    /// with a loud line.</summary>
    public const int MaxViews = DbFeed.MaxViews;

    /// <summary>One recorded view: everything the renderer needs to draw one <c>RenderScene</c>.</summary>
    public struct ViewRec
    {
        public DbId Scene, Camera;
        public Matrix4x4 View, Proj;
        public int X, Y, W, H;
        public float Near, Far, Fovy, Aspect, DepthNear, DepthFar;
        public Vector3 CamPos;
        public Quaternion CamRot;
        /// <summary>A world view (the scene has a tile grid) vs a GUI panel view: the same discriminator the
        /// engine forks <c>Scene::Render</c> on, and the one that decides which pass chain runs.</summary>
        public bool World;
        public bool Perspective;
#if CX_CONTACT_CAPTURE
        internal CX.Services.WorldCollision.WallFrameTrace.Solve? ContactSolve;
#endif
        /// <summary>This view's fog, resolved on the GAME thread at the fold. Per view and not per frame
        /// because the area's fog answers for the area's scene and a GUI panel's scene is not it; see
        /// <see cref="FrameHoist.FoldFog"/>.</summary>
        public FrameHoist.ViewFog Fog;
    }

    /// <summary>One frame's worth. Two of these ping-pong.</summary>
    public sealed class Frame
    {
        public readonly ViewRec[] Views = new ViewRec[MaxViews];
        public int ViewCount;
        /// <summary>Monotonic frame number, so a consumer can say WHICH frame it drew and a late one is
        /// visible rather than merely wrong.</summary>
        public long Index;
        /// <summary>Every ENGINE read the draw would do, done once on the game thread at the fold and carried
        /// across by value. See <see cref="FrameHoist"/>.</summary>
        public FrameHoist Hoist;
#if CX_CONTACT_CAPTURE
        internal readonly FramePublicationEvidence Evidence = new();
#endif

        public void Reset(long index)
        {
            ViewCount = 0;
            Index = index;
#if CX_CONTACT_CAPTURE
            Evidence.Reset();
#endif
        }
    }

    private static readonly Frame _a = new(), _b = new();
    /// <summary>The frame the GAME thread is filling. Only the game thread touches it.</summary>
    private static Frame _building = _a;
    /// <summary>The frame the RENDERER holds, or null between a release and the next publish. Written by the
    /// game thread under <see cref="_gate"/>, read by both.</summary>
    private static Frame? _published;
    private static readonly object _gate = new();
    private static long _frames, _dropped, _waits, _waitTicks;
    private static ExtenderLog? _log;
    private static bool _saidFull;
#if CX_CONTACT_CAPTURE
    private static long _evidenceEpoch = 1;
    private static FramePublicationReceipt _lastEvidence;
    private static CX.Services.WorldCollision.FinalViewReview _lastSpatial;
    // Historical last attempted sample; keyed by its own epoch/frame, not current clearance.
    internal static CX.Services.WorldCollision.FinalViewReview LastSpatialReview
    { get { lock(_gate)return _lastSpatial; } }
    private static readonly EffectiveViewReceipt[] _lastEffective=new EffectiveViewReceipt[MaxViews];
    private static FramePresentationTracker _presentation;
    private static readonly GraphicsRetirementHistory _retirement=new();
    internal static GraphicsRetirementReceipt GraphicsRetired(long epoch,long frame)
    { lock(_gate)return _retirement.Find(epoch,frame); }
    internal static void ObserveGraphicsTimeline(long device,long completed,bool ok)
    { lock(_gate)_retirement.Observe(device,completed,ok); }
    internal static FramePresentationReceipt LastPresentation
    { get { lock (_gate) return _presentation.Receipt; } }
    internal static bool TryEffectiveView(long epoch,long frame,int index,out EffectiveViewReceipt view)
    {
        lock (_gate)
        {
            view=default;
            if(!_lastEvidence.WorldListAcceptanceObserved||_lastEvidence.Epoch!=epoch||
                _lastEvidence.Frame!=frame||index<0||index>=_lastEvidence.Views)return false;
            view=_lastEffective[index];return view.Valid;
        }
    }
    internal static void ObservePresent(BackendPresentationStamp screen,FramePresentOutcome outcome,bool boundary)
    { lock (_gate) _presentation.Observe(screen,outcome,boundary); }
    internal static FramePublicationReceipt LastEvidence
    { get { lock (_gate) return _lastEvidence; } }
    // CameraService's game-thread producer; no native pointers retained.
    internal static void BeginCameraIntent()
    {
        var f=_building;
        f.Evidence.Begin(Volatile.Read(ref _evidenceEpoch),f.Index);
        f.Evidence.BeginIntent();
    }
    internal static void RecordCameraIntent(nint player,DbId camera,DbId body,Vector3 root,Vector3 eye,Quaternion rotation,float fovy)
    {
        var f=_building;
        long epoch=Volatile.Read(ref _evidenceEpoch);
        f.Evidence.Begin(epoch,f.Index);
        f.Evidence.RecordIntent(CameraIntentValue.Capture(epoch,f.Index,player,camera,body,root,eye,rotation,fovy));
    }
    internal static void BeginOrderedEvidence(Frame f)
    {
        lock (_gate) if (ReferenceEquals(f, _published))
        {
            f.Evidence.BeginDraw(_evidenceEpoch, f.Index);
            f.Evidence.CheckGeometry(FoldedGeometryMarks.Read(f.Index));
            f.Evidence.CheckIntentDb(_evidenceEpoch,f.Index);
        }
    }
    internal static void NoteOrderedEvidence(Frame f, int index, bool passReturned, WorldSubmitReceipt submission)
    {
        lock (_gate) if (ReferenceEquals(f, _published))
        {
            f.Evidence.Note(_evidenceEpoch, f.Index, index, in f.Views[index], passReturned, submission);
            f.Evidence.CheckGeometry(FoldedGeometryMarks.Read(f.Index));
            f.Evidence.CheckIntentDb(_evidenceEpoch,f.Index);
        }
    }
    internal static void EndOrderedEvidence(Frame f, bool completed)
    {
        lock (_gate) if (ReferenceEquals(f, _published))
        {
            f.Evidence.EndDraw(_evidenceEpoch, f.Index, completed);
            f.Evidence.CheckGeometry(FoldedGeometryMarks.Read(f.Index));
            f.Evidence.CheckIntentDb(_evidenceEpoch,f.Index);
        }
    }
#endif

    internal static void Attach(ExtenderLog log) => _log = log;

    /// <summary>This frame's number -- the one the game thread is filling. Bumped once per
    /// <see cref="Publish"/>, so a producer can say "this frame" without a hook of its own
    /// (<c>TextDoc.NextList</c> is what needs it).</summary>
    internal static long FrameSeq => _frames;

    /// <summary>The frame being built right now (game thread only).</summary>
    internal static Frame Building => _building;

    /// <summary>Record a view: the game issued a <c>RenderScene</c> for this scene through this camera. Order
    /// is the game's -- <c>CGuiPanel::RenderSceneViewFirst</c>/<c>Last</c> reorder the engine's own view list
    /// and the panels are drawn in that order, so the list is append-only here and never sorted.
    /// <para>Game thread, hot (once per view per frame), allocates nothing.</para></summary>
    public static void RequestView(DbId scene, DbId camera)
    {
        Frame f = _building;
#if CX_CONTACT_CAPTURE
        f.Evidence.Begin(Volatile.Read(ref _evidenceEpoch), f.Index);
#endif
        // The frame's window state is latched at its first view, because every view's rect and aspect come
        // off it and the game issues them all before the present boundary.
        if (f.ViewCount == 0) Seam.SeamFrame.Latch();
        if (f.ViewCount >= MaxViews)
        {
            _dropped++;
#if CX_CONTACT_CAPTURE
            f.Evidence.Omit();
#endif
            if (!_saidFull)
            {
                _saidFull = true;
                _log?.Always($"RenderSnapshot: more than {MaxViews} views in one frame -- this one is DROPPED "
                           + "and will not draw; raise MaxViews (the cap is a measured high-water mark, not a budget)");
            }
            return;
        }
        ref ViewRec r = ref f.Views[f.ViewCount];
#if CX_CONTACT_CAPTURE
        r.ContactSolve = null;
#endif
        r.Scene = scene;
        r.Camera = camera;
        SeamFrameRect(out float vx, out float vy, out float vw, out float vh, out float gui);
        Seam.GuiUpscale.Ask(camera, vx, vy, vw, vh, gui, out DbCamera.ViewUpscale up);
        if (!DbCamera.BuildView(camera, vx, vy, vw, vh, Seam.SeamFrame.ScreenW, Seam.SeamFrame.ScreenH, in up,
                                out AlloyView v))
        {
#if CX_CONTACT_CAPTURE
            f.Evidence.Omit();
#endif
            return;   // a degenerate rect: the engine skips such a view too, and an invalid one is not recorded
        }
        DbCamera.SetViewVolume(camera, v);
        if (DbCamera.HasGuiModel(in up)) v.View = DbCamera.GuiModel(in up) * v.View;
        r.View = v.View; r.Proj = v.Proj;
        r.X = v.X; r.Y = v.Y; r.W = v.W; r.H = v.H;
        r.Near = v.Near; r.Far = v.Far; r.Fovy = v.Fovy; r.Aspect = v.Aspect;
        r.DepthNear = v.DepthNear; r.DepthFar = v.DepthFar;
        r.Perspective = v.Perspective;
        r.CamPos = DbCamera.PosOf(camera);
        // RotOf, not the raw column, for the same reason PosOf is above it: a camera the game moves through
        // its sub-object writes ObjRot and leaves CamRot where NewCAurCamera left it (identity). The view
        // matrix is built from RotOf, so the raw column published a camera that looked straight DOWN while
        // the frame was drawn from the chase camera -- and every consumer of FrameInputs.SceneCamFwd (the
        // receiver-frustum caster cull, the cube-light visibility cull, the particle billboards) culled
        // against that downward cone.
        r.CamRot = DbCamera.RotOf(camera);
        r.World = SceneDb.Scenes.Valid(scene) && SceneDb.SceneIsWorld[scene.Index];
        f.ViewCount++;
    }

    private static void SeamFrameRect(out float x, out float y, out float w, out float h, out float gui)
    {
        Seam.SeamFrame.Viewport(out x, out y, out w, out h);
        gui = Seam.SeamFrame.GuiScale;
    }

    /// <summary>Fold this frame's dirty sets into the renderer's side and publish. Game thread, at the present
    /// boundary. The fold is a COUNT plus <see cref="DbTable.TakeDirty"/> here; the per-record work it drives
    /// is seam-feed's, called through <see cref="Fold"/> so the order -- fold, publish, game thread free -- is
    /// stated here. Blocks only if the renderer still holds frame N-1; the wait is counted and reported.</summary>
    public static Frame Publish()
    {
        Frame f = _building;
#if CX_CONTACT_CAPTURE
        f.Evidence.Begin(Volatile.Read(ref _evidenceEpoch), f.Index);
#endif
        // CX-188: the frame's ENGINE reads, FIRST -- before seam-feed's fold, which is where the records the
        // renderer draws are written, and before anything hands the frame across. Every read below is of
        // memory the game thread owns, so this is the only moment in the frame at which it may happen.
        FrameHoist.Fold(ref f.Hoist);
        for (int k = 0; k < f.ViewCount; k++)
        {
            FrameHoist.FoldFog(f.Views[k].Scene, in f.Hoist, out f.Views[k].Fog);
            if (f.Views[k].World && f.Views[k].Perspective) ReachFog(ref f.Views[k]);
        }
#if CX_WALL_CAPTURE
        PeninsulaWallTrace.Publish(f);
#endif
#if CX_CONTACT_CAPTURE
        CX.Services.WorldCollision.WallFrameTrace.Match(f);
#endif
        JumpFramingTrace.Published(f);
#if CX_CONTACT_CAPTURE
        var fold = Fold;
        f.Evidence.BeforeFold();
        fold?.Invoke(f);
        f.Evidence.AfterFold(fold != null);
        f.Evidence.MarkFoldedGeometry(FoldedGeometryMarks.Read(f.Index));
        f.Evidence.CheckIntentNative();
        f.Evidence.CaptureSpatial(f);
#else
        Fold?.Invoke(f);
#endif
#if CX_CAMERA_MOTION_REVIEW
        CX.Services.WorldCollision.CameraMotionReview.Publish(f);
#endif
        SceneDb.Objects.TakeDirty();
        SceneDb.Parts.TakeDirty();
        SceneDb.Scenes.TakeDirty();
        SceneDb.Cameras.TakeDirty();

        lock (_gate)
        {
            // _stopping as well as the held frame: a renderer that faulted while holding N-1 must not be able
            // to park the GAME thread here. Stand-downs null the frame too, so this is the second lock on the
            // one failure that would read as a frozen client rather than a bad frame.
            while (_published != null && !_stopping)
            {
                _waits++;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Monitor.Wait(_gate);
                _waitTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
            // CX-120: the fill target flips INSIDE the lock, BEFORE the frame is published and pulsed.
            // Flipping it after the lock left a window in which _published and _building named the same frame
            // -- a consumer woken by this pulse could Take() f and still see it as the one being filled. The
            // game thread is the only writer of _building either way, so nothing else changes; what changes is
            // that the invariant "the renderer never holds the frame being filled" is true at every instant a
            // consumer can observe, rather than merely by the time the publisher got round to it. That window
            // is what DbScene.SelfCheck's alias check caught intermittently under load, and the check was
            // right.
            _building = ReferenceEquals(f, _a) ? _b : _a;
            _published = f;
#if CX_CONTACT_CAPTURE
            _presentation=default;
            f.Evidence.Seal(_evidenceEpoch, f, _stopping);
            f.Evidence.CheckGeometry(FoldedGeometryMarks.Read(f.Index));
            f.Evidence.CheckIntentDb(_evidenceEpoch,f.Index);
#endif
            Monitor.PulseAll(_gate);
        }
        _frames++;
        _building.Reset(_frames);
        return f;
    }

    /// <summary>A world view's far plane out to where its fog is opaque (<see cref="SceneFog.FarForFog"/>), the
    /// projection rebuilt to match. The player is the camera's follow object, which is what the fog is measured from.</summary>
    private static void ReachFog(ref ViewRec r)
    {
        DbId follow = SceneDb.Cameras.Valid(r.Camera) ? SceneDb.CamFollow[r.Camera.Index] : default;
        float toPlayer = SceneDb.Objects.Valid(follow) ? Vector3.Distance(r.CamPos, SceneDb.ObjPos[follow.Index]) : -1f;
        float far = SceneFog.FarForFog(r.Far, r.Fog.On, r.Fog.Start, r.Fog.End, toPlayer);
        if (far <= r.Far) return;
        r.Far = far;
        r.Proj = AlloyCamera.Perspective(r.Fovy, r.Aspect, r.Near, far);
    }

    /// <summary>seam-feed's fold: rewrite the renderer's persistent records for the frame's dirty parts. Set
    /// once at boot; a null one means the renderer draws nothing new, which is a valid state only before the
    /// feed is armed.</summary>
    public static Action<Frame>? Fold;

    /// <summary>Take the published frame, waiting for one if none is up. Render thread. Null = the session is
    /// shutting down (<see cref="Stop"/> was called), which is the only way out of the wait.</summary>
    internal static Frame? Take()
    {
        lock (_gate)
        {
            while (_published == null && !_stopping) Monitor.Wait(_gate);
            Frame? f = _published;
#if CX_CONTACT_CAPTURE
            if (!_stopping && f != null) f.Evidence.Unsupported();
#endif
            return _stopping ? null : f;
        }
    }

    /// <summary>The renderer is done with the frame it took: the game thread may publish the next one. The ONE
    /// call that keeps the pipeline moving -- a draw that faults without releasing would hang the next publish,
    /// which is why the seam releases in a <c>finally</c>.</summary>
    internal static void Release()
    {
        lock (_gate)
        {
#if CX_CONTACT_CAPTURE
            if (_published is { } f)
            {
                _lastEvidence = f.Evidence.Release(_evidenceEpoch, f.Index);
                var screen=f.Evidence.CopyEffective(in _lastEvidence,_lastEffective);
                _presentation.Arm(in _lastEvidence,screen);
                _retirement.Arm(in _lastEvidence,screen,_lastEffective);
                if(f.Evidence.SpatialSample is { } sample)
                    _lastSpatial=sample.Retire(in _lastEvidence,_lastEffective);
            }
#endif
            _published = null;
            Monitor.PulseAll(_gate);
        }
    }

    private static volatile bool _stopping;

    /// <summary>Wake every waiter and keep them awake: the session is ending, or the render thread stood down
    /// and the single-threaded path takes over.</summary>
    internal static void Stop()
    {
        lock (_gate)
        {
            _stopping = true;
#if CX_CONTACT_CAPTURE
            ++_evidenceEpoch;
            _lastEvidence = default;
            _lastSpatial=default;
            _presentation=default;
            _retirement.Reset();
#endif
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Back to a usable state after a <see cref="Stop"/>, for the self-check's second pass.</summary>
    internal static void Resume()
    {
        lock (_gate)
        {
            _stopping = false;
#if CX_CONTACT_CAPTURE
            ++_evidenceEpoch;
            _lastEvidence = default;
            _lastSpatial=default;
            _presentation=default;
            _retirement.Reset();
#endif
            _published = null;
        }
    }

    /// <summary>The frame currently published, without taking it or waiting. The single-threaded path reads
    /// it to look a view up; it does NOT consume -- <see cref="Release"/> is still what hands the slot back.</summary>
    internal static Frame? Drain()
    {
        Frame? f;
        lock (_gate)
        {
            f = _published;
#if CX_CONTACT_CAPTURE
            f?.Evidence.Unsupported();
#endif
        }
        return f;
    }

    internal static string Stats(int _)
    {
        double waitMs = _waitTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        string s = $"snapshot: {_frames} frames, {_waits} publish waits ({waitMs:F1} ms total)";
        if (_dropped > 0) s += $", {_dropped} views DROPPED (over the {MaxViews} cap)";
        _waits = 0; _waitTicks = 0;
        return s;
    }
}
