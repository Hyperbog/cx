using System;
using System.Numerics;

/// <summary>Identity of the inputs to a single clearance decision.</summary>
internal readonly record struct MovementRevision(
    ulong Session, uint Actor, uint Area, ulong RigProfile, ulong Projection, ulong Geometry);

/// <summary>An already-certified straight prefix, with an exclusive expiry on a monotonic clock.</summary>
internal readonly record struct MovementPermit(
    ulong Id, MovementRevision Revision, Vector3 Start, Vector3 Limit, long IssuedAt, long ExpiresAt);

internal enum NativeStepKind { Unverified, Refused, AppliedStraightPrefix }

/// <summary>
/// A receipt uses the actual native start and end. AppliedStraightPrefix requires a
/// future adapter to prove the traversed segment independently of its endpoints.
/// </summary>
internal readonly record struct MovementReceipt(
    ulong PermitId, MovementRevision Revision, NativeStepKind Kind,
    Vector3 Start, Vector3 End, double Fraction);

internal enum AcknowledgmentStatus { Ignored, Refused, Applied, Reattest }

/// <summary>A null root requires a fresh clearance check before another permit can be issued.</summary>
internal readonly record struct MovementBaseline(MovementRevision Revision, Vector3? Root, MovementPermit? Pending);

internal readonly record struct AcknowledgmentResult(AcknowledgmentStatus Status, MovementBaseline Baseline);

/// <summary>
/// Offline transition for a single state owner. Issuance owns unique permit IDs and route certification.
/// </summary>
internal static class MovementAcknowledgment
{
    internal static AcknowledgmentResult Apply(
        MovementBaseline baseline, MovementRevision current, long now, MovementReceipt receipt)
    {
        AcknowledgmentResult reattest = new(AcknowledgmentStatus.Reattest, new(current, null, null));
        if (baseline.Revision != current)
            return reattest;
        if (baseline.Pending is not { } permit)
            return new(AcknowledgmentStatus.Ignored, baseline);

        if (permit.Revision != current || now < permit.IssuedAt || now >= permit.ExpiresAt ||
            baseline.Root is not { } root || !Finite(root) || permit.Start != root || !Finite(permit.Limit))
            return reattest;

        if (receipt.PermitId != permit.Id || receipt.Revision != permit.Revision)
            return new(AcknowledgmentStatus.Ignored, baseline);

        if (receipt.Start != permit.Start || !Finite(receipt.End))
            return reattest;

        if (receipt.Kind == NativeStepKind.Refused && receipt.End == root)
            return new(AcknowledgmentStatus.Refused, new(current, root, null));

        if (receipt.Kind != NativeStepKind.AppliedStraightPrefix ||
            !double.IsFinite(receipt.Fraction) || receipt.Fraction < 0 || receipt.Fraction > 1 ||
            receipt.End != PrefixPoint(permit.Start, permit.Limit, receipt.Fraction))
            return reattest;

        return new(AcknowledgmentStatus.Applied, new(current, receipt.End, null));
    }

    internal static bool Finite(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    /// <summary>The offline encoding rounds each certified coordinate to float once.</summary>
    internal static Vector3 PrefixPoint(Vector3 start, Vector3 end, double fraction)
    {
        if (fraction == 0) return start;
        if (fraction == 1) return end;
        return new(
            (float)(start.X + ((double)end.X - start.X) * fraction),
            (float)(start.Y + ((double)end.Y - start.Y) * fraction),
            (float)(start.Z + ((double)end.Z - start.Z) * fraction));
    }
}
