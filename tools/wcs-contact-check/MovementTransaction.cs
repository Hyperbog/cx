using System;
using System.Numerics;

internal enum ClearanceVerdict { Unknown, Denied, Limited, Clear }

/// <summary>Trusted policy output, not proof manufactured from endpoints. The certifier
/// must cover every rounded prefix of Start to Limit, including numeric error, animation,
/// projection, terrain and geometry for the stated revision and time interval.</summary>
internal readonly record struct RouteCertificate(MovementRevision Revision, Vector3 Start,
    Vector3 Requested, double Fraction, ClearanceVerdict Verdict, long ValidFrom, long ValidUntil);

/// <summary>Engine-free, single-owner, synchronous transaction prototype. No native
/// calls or concurrency. Begin/Complete bracket one proven native write; no callback
/// may issue, attest or cancel during it. All ticks share one monotonic clock.</summary>
internal sealed class MovementTransaction
{
    internal MovementBaseline Baseline { get; private set; }
    private ulong _sequence;
    private long _lastTick = long.MinValue;
    private bool _begun;

    private bool Clock(long now)
    {
        if (now < _lastTick) return false;
        _lastTick = now;
        return true;
    }

    private void Invalidate(MovementRevision revision)
    {
        Baseline = new(revision, null, null);
        _begun = false;
    }

    // Only at a native quiescent boundary; a correction is never a permitted step.
    internal bool Observe(MovementRevision revision, Vector3 actual, long now)
    {
        if (_begun) return false;
        if (!Clock(now) || Baseline.Revision != revision ||
            Baseline.Root is not { } root || !MovementAcknowledgment.Finite(actual) ||
            actual != root || (Baseline.Pending is { } p && now >= p.ExpiresAt))
        {
            Invalidate(revision);
            return false;
        }
        return true;
    }

    private static bool Valid(RouteCertificate c, MovementRevision revision, Vector3 actual, long now)
        => c.Revision == revision && c.Start == actual &&
            MovementAcknowledgment.Finite(actual) && MovementAcknowledgment.Finite(c.Requested) &&
            c.ValidFrom <= now && now < c.ValidUntil &&
            (c.Verdict == ClearanceVerdict.Clear && c.Fraction == 1 ||
             c.Verdict == ClearanceVerdict.Limited && c.Fraction > 0 && c.Fraction < 1);

    // Fresh independent point clearance, not a reset based solely on observed coordinates.
    internal bool Attest(MovementRevision revision, Vector3 actual, long now, RouteCertificate point)
    {
        if (_begun) return false;
        Observe(revision, actual, now);
        if (!Clock(now) || Baseline.Pending.HasValue || !Valid(point, revision, actual, now) ||
            point.Verdict != ClearanceVerdict.Clear || point.Requested != actual) return false;
        Baseline = new(revision, actual, null);
        return true;
    }

    internal MovementPermit? Issue(MovementRevision revision, Vector3 actual, long now, RouteCertificate route)
    {
        if (!Observe(revision, actual, now) || Baseline.Pending.HasValue ||
            !Valid(route, revision, actual, now) || _sequence == ulong.MaxValue) return null;
        Vector3 limit = MovementAcknowledgment.PrefixPoint(actual, route.Requested, route.Fraction);
        if (!MovementAcknowledgment.Finite(limit) || limit == actual) return null;
        MovementPermit permit = new(++_sequence, revision, actual, limit, now, route.ValidUntil);
        Baseline = Baseline with { Pending = permit };
        return permit;
    }

    // This is a gate, not the implementation of the native route certificate.
    internal bool Begin(MovementRevision revision, Vector3 actual, long now, ulong id)
    {
        if (!Observe(revision, actual, now) || Baseline.Pending is not { } p || p.Id != id)
            return false;
        _begun = true;
        return true;
    }

    internal bool Cancel(MovementRevision revision, Vector3 actual, long now, ulong id)
    {
        if (!Observe(revision, actual, now) || Baseline.Pending is not { } p || p.Id != id)
            return false;
        Baseline = Baseline with { Pending = null };
        return true;
    }

    // A synchronous completion must precede expiry. Late delivery is not accepted
    // even if a claimed commit tick was earlier: no trusted commit clock exists yet.
    // actual is the independent native readback, not a copy of receipt.End.
    internal AcknowledgmentStatus Complete(MovementRevision revision, Vector3 actual, long now,
        MovementReceipt receipt)
    {
        if (!_begun)
        {
            if (!Observe(revision, actual, now)) return AcknowledgmentStatus.Reattest;
            if (Baseline.Pending is not { } pending || pending.Id != receipt.PermitId)
                return AcknowledgmentStatus.Ignored;
            Invalidate(revision); // matching receipt without precommit gate
            return AcknowledgmentStatus.Reattest;
        }
        _begun = false;
        if (!Clock(now) || Baseline.Pending is not { } p || p.Id != receipt.PermitId ||
            receipt.End != actual || (receipt.Kind == NativeStepKind.Refused && receipt.Fraction != 0))
        {
            Invalidate(revision);
            return AcknowledgmentStatus.Reattest;
        }
        AcknowledgmentResult result = MovementAcknowledgment.Apply(Baseline, revision, now, receipt);
        if (result.Status == AcknowledgmentStatus.Ignored)
        {
            Invalidate(revision); // mismatched revision of in-flight receipt
            return AcknowledgmentStatus.Reattest;
        }
        Baseline = result.Baseline;
        return result.Status;
    }
}
