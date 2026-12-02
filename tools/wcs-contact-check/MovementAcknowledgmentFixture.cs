using System;
using System.Numerics;

internal static class MovementAcknowledgmentFixture
{
    /// <summary>Hand-written roots and outcomes for a diagonal 3D permit and its receipts.</summary>
    internal static void Check()
    {
        MovementRevision revision = new(1, 10, 20, 2, 3, 4);
        Vector3 start = new(10, 20, 4), limit = new(12, 16, 5);
        Vector3 quarter = new(10.5f, 19, 4.25f);
        MovementPermit permit = new(7, revision, start, limit, 100, 110);
        MovementBaseline baseline = new(revision, start, permit);
        MovementReceipt partial = new(7, revision, NativeStepKind.AppliedStraightPrefix, start, quarter, .25);
        MovementBaseline advanced = new(revision, quarter, null);
        MovementBaseline unchanged = new(revision, start, null);

        Expect(MovementAcknowledgment.Apply(baseline, revision, 100, partial),
            AcknowledgmentStatus.Applied, advanced, "certified 3D partial step");
        Expect(MovementAcknowledgment.Apply(baseline, revision, 109, partial with { End = limit, Fraction = 1 }),
            AcknowledgmentStatus.Applied, new(revision, limit, null), "full acknowledgment at last valid tick");
        Expect(MovementAcknowledgment.Apply(baseline, revision, 105, partial with { End = start, Fraction = 0 }),
            AcknowledgmentStatus.Applied, unchanged, "zero progress consumes the permit");
        Expect(MovementAcknowledgment.Apply(advanced, revision, 105, partial),
            AcknowledgmentStatus.Ignored, advanced, "duplicate receipt cannot advance the root");
        Expect(MovementAcknowledgment.Apply(unchanged, revision, 105, partial),
            AcknowledgmentStatus.Ignored, unchanged, "duplicate still ignored after no progress");

        MovementBaseline newer = new(revision, start, permit with { Id = 8 });
        Expect(MovementAcknowledgment.Apply(newer, revision, 105, partial),
            AcknowledgmentStatus.Ignored, newer, "old receipt leaves the newer permit available");
        Expect(MovementAcknowledgment.Apply(newer, revision, 106, partial with { PermitId = 8 }),
            AcknowledgmentStatus.Applied, advanced, "the matching newer receipt can still commit");
        Expect(MovementAcknowledgment.Apply(baseline, revision, 105,
                partial with { Revision = revision with { Session = 9 } }),
            AcknowledgmentStatus.Ignored, baseline, "receipt from another session");

        MovementReceipt refusal = partial with { Kind = NativeStepKind.Refused, End = start, Fraction = 0 };
        Expect(MovementAcknowledgment.Apply(baseline, revision, 105, refusal),
            AcknowledgmentStatus.Refused, unchanged, "native denial consumes intent without advancing");
        Expect(MovementAcknowledgment.Apply(unchanged, revision, 106, partial),
            AcknowledgmentStatus.Ignored, unchanged, "late success cannot resurrect denied intent");
        ExpectReattest(baseline, revision, 105, refusal with { End = quarter }, "refusal with observed motion");
        ExpectReattest(baseline, revision, 105, partial with { Kind = NativeStepKind.Unverified },
            "matching endpoint cannot certify an unobserved route");
        ExpectReattest(baseline, revision, 105, partial with { Start = new(10, 20, 3) }, "different native origin");
        ExpectReattest(baseline, revision, 105, partial with { End = new(10.5f, 19, 4) }, "deviation in height");
        ExpectReattest(baseline, revision, 105, partial with { End = new(13, 14, 5.5f), Fraction = 1.5 },
            "point beyond the certified prefix");
        ExpectReattest(baseline, revision, 105, partial with { End = new(9, 22, 3.5f), Fraction = -.5 },
            "point behind the certified origin");
        ExpectReattest(baseline, revision, 105, partial with { Fraction = double.NaN }, "unknown progress");
        ExpectReattest(baseline, revision, 105, partial with { End = new(float.PositiveInfinity, 19, 4.25f) },
            "nonfinite native position");
        ExpectReattest(baseline, revision, 99, partial, "clock before issuance");
        ExpectReattest(baseline, revision, 110, partial, "expiry boundary");
        ExpectReattest(baseline, revision with { Actor = 11 }, 105, partial, "actor changed");
        ExpectReattest(baseline, revision with { Area = 21 }, 105, partial, "area changed");
        ExpectReattest(baseline, revision with { RigProfile = 9 }, 105, partial, "rig changed");
        ExpectReattest(baseline, revision with { Projection = 9 }, 105, partial, "projection changed");
        ExpectReattest(baseline, revision with { Geometry = 9 }, 105, partial, "geometry changed");
        ExpectReattest(advanced, revision with { Session = 9 }, 105, partial,
            "an idle baseline expires on session change");
        ExpectReattest(new(revision, quarter, permit), revision, 105, partial,
            "baseline was moved by native correction");
        ExpectReattest(new(revision, null, permit), revision, 105, partial, "uncertified starting baseline");

        Console.WriteLine("EFP_MOVEMENT_ACKNOWLEDGMENT_SELFCHECK_PASS");
    }

    private static void ExpectReattest(
        MovementBaseline baseline, MovementRevision current, long now, MovementReceipt receipt, string label) =>
        Expect(MovementAcknowledgment.Apply(baseline, current, now, receipt),
            AcknowledgmentStatus.Reattest, new(current, null, null), label);

    private static void Expect(
        AcknowledgmentResult result, AcknowledgmentStatus expected, MovementBaseline baseline, string label)
    {
        if (result.Status != expected || result.Baseline != baseline)
            throw new InvalidOperationException($"Movement acknowledgment: {label}, got {result}");
    }
}
