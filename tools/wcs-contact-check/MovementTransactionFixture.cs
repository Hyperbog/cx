using System;
using System.Numerics;

internal static class MovementTransactionFixture
{
    internal static void Check()
    {
        var r = new MovementRevision(1, 10, 20, 2, 3, 4);
        Vector3 a = new(10, 20, 4), b = new(12, 16, 5), half = new(11, 18, 4.5f);
        RouteCertificate point = new(r, a, a, 1, ClearanceVerdict.Clear, 100, 110);
        RouteCertificate route = new(r, a, b, .5, ClearanceVerdict.Limited, 100, 110);
        int checks = 0;
        void Expect(bool ok, string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Movement transaction: " + label);
        }
        MovementTransaction Fresh()
        {
            var t = new MovementTransaction();
            Expect(t.Attest(r, a, 100, point), "fresh independent point");
            return t;
        }
        MovementPermit Issue(MovementTransaction t)
        {
            var permit = t.Issue(r, a, 101, route);
            Expect(permit.HasValue && permit.Value.Limit == half, "certified 3D limited endpoint");
            return permit!.Value;
        }
        MovementReceipt Receipt(MovementPermit p) =>
            new(p.Id, r, NativeStepKind.AppliedStraightPrefix, a, half, 1);
        var t = Fresh();
        Expect(t.Issue(r, a, 101, route with { Verdict = ClearanceVerdict.Unknown }) == null, "unknown");
        Expect(t.Issue(r, a, 101, route with { Verdict = ClearanceVerdict.Denied }) == null, "denied");
        Expect(t.Issue(r, a, 101, route with { Fraction = double.NaN }) == null, "nonfinite fraction");
        Expect(t.Issue(r, a, 101, route with { ValidFrom = 102 }) == null, "not yet valid");
        Expect(t.Issue(r, a, 101, route with { Revision = r with { Geometry = 99 } }) == null, "wrong geometry");
        Expect(t.Issue(r, a, 101, route with { Requested = a }) == null, "zero progress not issued");
        var p = Issue(t);
        Expect(t.Issue(r, a, 102, route) == null, "one pending permit");
        Expect(!t.Begin(r, a, 102, p.Id + 1), "wrong permit id");
        Expect(t.Begin(r, a, 102, p.Id), "begin");
        Expect(!t.Begin(r, a, 102, p.Id), "no duplicate begin");
        Expect(!t.Cancel(r, a, 102, p.Id), "no cancellation in native call");
        Expect(!t.Attest(r, a, 102, point), "no reattest in native call");
        Expect(t.Complete(r, half, 103, Receipt(p)) == AcknowledgmentStatus.Applied &&
            t.Baseline.Root == half && t.Baseline.Pending == null, "commit actual root");
        Expect(t.Complete(r, half, 104, Receipt(p)) == AcknowledgmentStatus.Ignored, "duplicate");
        Expect(!t.Observe(r, b, 105) && t.Baseline.Root == null, "external correction");
        Expect(!t.Attest(r, b, 105, point), "old point cannot reattest new root");

        t = Fresh(); p = Issue(t);
        Expect(t.Cancel(r, a, 102, p.Id), "cancel unused permit");
        var next = t.Issue(r, a, 103, route);
        Expect(next.HasValue && next.Value.Id > p.Id, "unique permit IDs");
        Expect(t.Complete(r, a, 104, Receipt(p)) == AcknowledgmentStatus.Ignored &&
            t.Baseline.Pending == next, "late receipt cannot consume newer permit");
        Expect(t.Begin(r, a, 105, next!.Value.Id), "new permit begins");
        Expect(t.Complete(r, a, 106, Receipt(next.Value) with {
            Kind = NativeStepKind.Refused, End = a, Fraction = 0 }) == AcknowledgmentStatus.Refused &&
            t.Baseline.Root == a, "native refusal");

        t = Fresh(); p = Issue(t);
        Expect(!t.Begin(r, a, 110, p.Id) && t.Baseline.Root == null, "exclusive expiry");
        t = Fresh(); p = Issue(t);
        Expect(t.Begin(r, a, 109, p.Id), "last valid tick");
        Expect(t.Complete(r, half, 110, Receipt(p)) == AcknowledgmentStatus.Reattest &&
            t.Baseline.Root == null, "late synchronous completion");
        t = Fresh(); p = Issue(t);
        Expect(t.Complete(r, a, 102, Receipt(p)) == AcknowledgmentStatus.Reattest, "no precommit");
        t = Fresh(); p = Issue(t);
        Expect(t.Begin(r, a, 102, p.Id), "begin for readback");
        Expect(t.Complete(r, b, 103, Receipt(p)) == AcknowledgmentStatus.Reattest, "readback mismatch");
        t = Fresh(); p = Issue(t);
        Expect(t.Begin(r, a, 102, p.Id), "begin for revision");
        Expect(t.Complete(r with { Projection = 99 }, half, 103, Receipt(p)) ==
            AcknowledgmentStatus.Reattest, "projection changes in call");
        t = Fresh(); p = Issue(t);
        Expect(!t.Begin(r, a, 100, p.Id) && t.Baseline.Root == null, "clock regresses");
        t = Fresh(); p = Issue(t);
        Expect(!t.Begin(r with { RigProfile = 99 }, a, 102, p.Id), "rig revision");
        Expect(t.Baseline.Root == null, "revision invalidates root");
        Console.WriteLine($"EFP_MOVEMENT_TRANSACTION_SELFCHECK_PASS ({checks} assertions)");
    }
}
