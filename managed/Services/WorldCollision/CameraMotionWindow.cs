#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct MotionTriangle(Vector3 A, Vector3 B, Vector3 C);
internal readonly record struct MotionOwner(uint Actor, uint Area, ulong Epoch);
internal enum MotionDecision { Pending, Clear, Limited, InitialContact, ContactEscape }
internal readonly record struct MotionResult(MotionDecision Decision, Vector3 Endpoint, string? Reason = null);

// Immutable by-value geometry across the client/host thread boundary.
// Actor and area IDs must be canonicalized by the eventual native adapter;
// epoch changes on scene, actor, projection, orientation or mode invalidation.
internal sealed partial class CameraMotionWindow
{
    internal const int MaxTriangles = 8192;
    internal const long LifetimeMs = 100;
    private const float Margin = .01f;
    private readonly MotionTriangle[] _triangles;
    private readonly MotionOwner _owner;
    private readonly long _tick;
    private readonly CameraEnvelope _envelope;
    private readonly CameraEnvelope? _clearReference;
    private readonly bool _historyUnverified;
    private readonly Vector3 _root, _lo, _hi;

    private CameraMotionWindow(MotionOwner owner, long tick, CameraEnvelope envelope,
        Vector3 root, Vector3 lo, Vector3 hi, ReadOnlySpan<MotionTriangle> triangles,
        CameraEnvelope? clearReference)
        : this(owner,tick,envelope,root,lo,hi,triangles.ToArray(),clearReference,false) { }

    private CameraMotionWindow(MotionOwner owner,long tick,CameraEnvelope envelope,Vector3 root,
        Vector3 lo,Vector3 hi,MotionTriangle[] triangles,CameraEnvelope? clearReference,bool historyUnverified)
    {
        _owner=owner; _tick=tick; _envelope=envelope; _root=root;
        _lo=lo; _hi=hi; _triangles=triangles; _clearReference=clearReference;
        _historyUnverified=historyUnverified;
    }

    internal static CameraMotionWindow? Create(MotionOwner owner, long tick, CameraEnvelope envelope,
        Vector3 root, Vector3 lo, Vector3 hi, ReadOnlySpan<MotionTriangle> triangles, bool complete,
        CameraEnvelope? clearReference = null)
    {
        if (!complete || owner.Actor == 0 || owner.Area == 0 || owner.Epoch == 0 || tick < 0 ||
            triangles.Length > MaxTriangles || !FiniteWallFace.Finite(root) ||
            !FiniteWallFace.Finite(lo) || !FiniteWallFace.Finite(hi) ||
            !envelope.TrySweptBounds(Vector3.Zero, out var a, out var b) || !Contains(lo, hi, a, b)) return null;
        foreach (var t in triangles)
            if (!FiniteWallFace.Finite(t.A) || !FiniteWallFace.Finite(t.B) || !FiniteWallFace.Finite(t.C) ||
                !(Vector3.Cross(t.B-t.A,t.C-t.A).LengthSquared() > 1e-14f)) return null;
        // Recheck the supplied historical pose against this exact geometry
        // and coverage. Invalid evidence does not invalidate ordinary sweeps,
        // but can never authorize escape. The live publisher must separately
        // attest provenance, identity and continuity before supplying it.
        if (clearReference is { } reference)
        {
            if (!reference.TrySweptBounds(Vector3.Zero,out var rlo,out var rhi) ||
                !Contains(lo,hi,rlo,rhi)) clearReference=null;
            else foreach (var t in triangles)
                if (reference.SweepTriangle(t.A,t.B,t.C,Vector3.Zero,out _) != EnvelopeContact.Clear)
                { clearReference=null; break; }
        }
        return new(owner, tick, envelope, root, lo, hi, triangles, clearReference);
    }

    internal CameraEnvelope Pose => _envelope;
    internal CameraEnvelope? ClearReference => _clearReference;

    internal bool IsClear(in CameraEnvelope pose)
    {
        if (!pose.TrySweptBounds(Vector3.Zero,out var lo,out var hi) || !Contains(_lo,_hi,lo,hi))
            return false;
        foreach (var t in _triangles)
            if (Touches(t,lo,hi) && pose.SweepTriangle(t.A,t.B,t.C,Vector3.Zero,out _)!=EnvelopeContact.Clear)
                return false;
        return true;
    }

    internal string? BridgeFailure(in CameraEnvelope reference)
    {
        if (!reference.TryBridgeBounds(_envelope,out var delta,out var lo,out var hi,out bool fixedShape) ||
            !Contains(_lo,_hi,lo,hi)) return "bridge_coverage";
        // Shared work bound for the entire bridge, not per triangle alone.
        int rotationBudget=2048;
        foreach (var t in _triangles)
        {
            if (!Touches(t,lo,hi)) continue;
            if (fixedShape)
            {
                if (reference.SweepTriangle(t.A,t.B,t.C,delta,out _)!=EnvelopeContact.Clear)
                    return "bridge_contact";
            }
            else
            {
                var sweep=reference.SweepPose(_envelope,t,ref rotationBudget);
                if (sweep==PoseSweep.Contact) return "rotation_contact";
                if (sweep!=PoseSweep.Clear) return "rotation_unresolved";
            }
        }
        return null;
    }

    // Examine the adjacent observed segment, not the increasingly distant
    // historical anchor. Every possibly touched triangle must be accounted
    // for; missing coverage or an unknown side cannot silently clear an episode.
    internal bool TraceLocal(in CameraEnvelope previous,CameraContactEpisode episode)
    {
        if (!previous.TryBridgeBounds(_envelope,out var delta,out var lo,out var hi,out bool fixedShape) ||
            !Contains(_lo,_hi,lo,hi)) return false;
        int budget=2048;
        foreach (var t in _triangles)
        {
            if (!Touches(t,lo,hi)) continue;
            bool clear=fixedShape
                ? previous.SweepTriangle(t.A,t.B,t.C,delta,out _)==EnvelopeContact.Clear
                : previous.SweepPose(_envelope,t,ref budget)==PoseSweep.Clear;
            if (!clear && !episode.Record(previous,t)) return false;
        }
        return true;
    }

    // New immutable wrapper, sharing only the already-owned triangle array.
    // A reference outside this publication's geometry cannot authorize escape.
    internal CameraMotionWindow WithHistory(CameraEnvelope? reference,bool continuous)
        => new(_owner,_tick,_envelope,_root,_lo,_hi,_triangles,
            reference is { } p && IsClear(p) ? p : null,!continuous);

    // Only a fully covered, current sweep can authorize a candidate. Evaluate
    // the actual root and the native path start independently; neither a stale
    // path origin nor an initial overlap can be silently declared safe.
    internal MotionResult Evaluate(MotionOwner owner, long tick, Vector3 actual, Vector3 start, Vector3 end)
    {
        if (owner != _owner) return new(MotionDecision.Pending,start,"owner");
        if (tick < _tick || tick - _tick >= LifetimeMs) return new(MotionDecision.Pending,start,"expired");
        if (!FiniteWallFace.Finite(actual) || !FiniteWallFace.Finite(start) || !FiniteWallFace.Finite(end))
            return new(MotionDecision.Pending,start,"nonfinite");
        var a = From(actual, end);
        var b = actual == start ? a : From(start, end);
        if (a.Decision == MotionDecision.Pending) return a with { Endpoint=start };
        if (b.Decision == MotionDecision.Pending) return b;
        if (a.Decision == MotionDecision.InitialContact || b.Decision == MotionDecision.InitialContact)
            return new(MotionDecision.InitialContact,start,
                a.Decision == MotionDecision.InitialContact ? a.Reason : b.Reason);
        if (_historyUnverified &&
            (a.Decision is MotionDecision.Clear or MotionDecision.Limited) &&
            (b.Decision is MotionDecision.Clear or MotionDecision.Limited))
            return new(MotionDecision.Pending,start,"history_unverified");
        // A limited endpoint computed from a different origin may be off the
        // native requested segment. Refuse instead of inventing a redirect.
        if (actual != start && (a.Decision == MotionDecision.Limited || b.Decision == MotionDecision.Limited))
            return new(MotionDecision.Limited, start);
        if (a.Decision == MotionDecision.ContactEscape || b.Decision == MotionDecision.ContactEscape)
        {
            if (b.Decision == MotionDecision.Limited) return b;
            return new(MotionDecision.ContactEscape,end,
                a.Reason=="retreat" || b.Reason=="retreat" ? "retreat" : "tangent");
        }
        return b;
    }

    private MotionResult From(Vector3 start, Vector3 end)
    {
        var pending = new MotionResult(MotionDecision.Pending, start,"invalid_sweep");
        Vector3 delta = end - start;
        if (!_envelope.TryTranslate(start - _root, out var moved) ||
            !moved.TrySweptBounds(delta, out var lo, out var hi)) return pending;
        if (!Contains(_lo,_hi,lo,hi)) return new(MotionDecision.Pending,start,"outside_coverage");
        float fraction = 1f;
        bool impact = false, initial = false, retreat = false;
        string? hold = null;
        foreach (var t in _triangles)
        {
            if (!Touches(t,lo,hi)) continue;
            var hit = moved.SweepTriangle(t.A,t.B,t.C,delta,out float f);
            if (hit == EnvelopeContact.Invalid) return pending;
            if (hit == EnvelopeContact.InitialContact)
            {
                initial = true;
                ContactDirection direction = _clearReference?.DirectionFromClearSide(t.A,t.B,t.C,delta)
                    ?? ContactDirection.Unknown;
                if (direction == ContactDirection.Unknown) hold ??= "unknown_clear_side";
                else if (direction == ContactDirection.Inward) hold = "inward_contact";
                else if (direction == ContactDirection.Retreat) retreat = true;
            }
            if (hit == EnvelopeContact.Impact) { impact = true; fraction = MathF.Min(fraction,f); }
        }
        // Every initial contact must be non-worsening. Even a safe escape
        // remains subject to new finite-triangle impacts along its path.
        if (hold != null) return new(MotionDecision.InitialContact,start,hold);
        if (!impact) return initial
            ? new(MotionDecision.ContactEscape,end,retreat ? "retreat" : "tangent")
            : new(MotionDecision.Clear,end);
        float length = delta.Length();
        if (!float.IsFinite(length) || length <= 0f) return pending;
        // Stop short of contact without changing direction or moving the root.
        return new(MotionDecision.Limited,start + delta * MathF.Max(0f,fraction-Margin/length));
    }

    private static bool Touches(in MotionTriangle t,Vector3 lo,Vector3 hi)
    {
        Vector3 a=Vector3.Min(t.A,Vector3.Min(t.B,t.C)), b=Vector3.Max(t.A,Vector3.Max(t.B,t.C));
        return lo.X<=b.X && hi.X>=a.X && lo.Y<=b.Y && hi.Y>=a.Y && lo.Z<=b.Z && hi.Z>=a.Z;
    }

    private static bool Contains(Vector3 lo, Vector3 hi, Vector3 a, Vector3 b) =>
        a.X>=lo.X && a.Y>=lo.Y && a.Z>=lo.Z && b.X<=hi.X && b.Y<=hi.Y && b.Z<=hi.Z;
}
#endif
