using System;
using System.Numerics;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

internal static class PeninsulaClearanceFixture
{
    internal static void Check()
    {
        var origin = new Vector3(141.7f, 44.65f, 4.2f);
        var overlap = new Vector3(141.7f, 44.40f, 4.2f);
        var preStop = new Vector3(141.7f, 44.58f, 4.2f);
        var besideEnd = new Vector3(142.76f, 44.58f, 4.2f);
        var below = new Vector3(141.7f, 44.58f, 3.99f);
        var inward = new Vector2(0f, -.10f);

        Expect(!Blocks(origin, origin, inward), "approach before support limit");
        Expect(Blocks(preStop, preStop, inward), "inward consumes support clearance");
        Expect(Blocks(origin, preStop, inward), "desired path leads root");
        Expect(Blocks(preStop, origin, inward), "actual root leads desired");
        Expect(!Blocks(preStop, preStop, new(.10f, 0f)), "pure tangent");
        Expect(Blocks(overlap, overlap, inward), "initial overlap cannot deepen");
        Expect(!Blocks(overlap, overlap, -inward), "initial overlap can retreat");
        Expect(!Blocks(overlap, overlap, Vector2.Zero), "idle never forces movement");
        Expect(!Blocks(besideEnd, besideEnd, inward), "outside finite interior");
        Expect(!Blocks(below, below, inward), "different floor");
        Expect(!Blocks(preStop, preStop, new(float.NaN, -.1f)), "invalid request");
        var stop = origin with { Y = FaceY + Support };
        var full = origin with { Y = 44.11f };
        Expect(BlocksCandidate(origin, origin, full), "full native goal would penetrate");
        Expect(!BlocksCandidate(origin, origin, stop), "shortened goal touches support");
        Expect(BlocksCandidate(origin, origin, stop with { Y = MathF.BitDecrement(stop.Y) }), "strictly inward of support");
        Expect(!BlocksCandidate(overlap, overlap, overlap with { X = 141.8f }), "overlap permits tangent");
        Expect(!BlocksCandidate(overlap, overlap, overlap with { Y = 44.45f }), "overlap permits outward progress");
        Expect(BlocksCandidate(overlap, overlap, full), "overlap cannot deepen");
        Expect(BlocksCandidate(origin, overlap, overlap), "stale inward start cannot hide new overlap from actual");
        Expect(!BlocksCandidate(overlap, origin, overlap), "stale outward start permits idle at actual");
        Expect(!BlocksCandidate(overlap, origin, overlap with { Y = 44.45f }), "stale outward start permits escape");
        Expect(BlocksCandidate(origin, origin with { X = 140.55f }, full with { X = 146f }), "native start crosses inside when actual trajectory exits finite span");
        Expect(!BlocksCandidate(origin, origin, full with { X = 147f }), "crosses outside finite trial span");
        Expect(BlocksCandidate(origin, origin, full with { X = 143f }), "ends outside span after crossing inside");
        Expect(!BlocksCandidate(origin, origin, full with { Z = 4f }), "goal on a different floor");
        Expect(!BlocksCandidate(origin, origin, full with { Z = float.NaN }), "invalid goal height");
        Expect(!BlocksCandidate(origin, below, full), "unattested path start floor");
        Expect(!BlocksCandidate(origin, origin, full with { X = float.PositiveInfinity }), "invalid goal coordinate");
        const uint taggedId = 0x80000000;
        Expect(MatchesArea(0x2c0, 0x800002c0, taggedId), "live Peninsula host/client ID pair");
        Expect(!MatchesArea(0x2c0, 0x2c0, taggedId), "untagged client ID");
        Expect(!MatchesArea(0x2c1, 0x800002c0, taggedId), "another authoritative area");
        Expect(!MatchesArea(0x800002c0, 0x800002c0, taggedId), "tagged host ID");
        Expect(!MatchesArea(0x7f000000, 0xff000000, taggedId), "invalid server ID");
        Expect(!MatchesArea(0, 0x80000000, taggedId), "missing host area");

        var observedRoot = new Vector3(141.71135f, 45.1861f, 4.2f);
        var observedGoal = new Vector3(141.68901f, 44.386414f, 4.2f);
        var boundedGoal = LimitPrediction(observedRoot, observedRoot, observedGoal);
        Expect(boundedGoal == observedGoal with { Y = stop.Y }, "observed prediction limits only the inward component");
        Expect(!BlocksCandidate(observedRoot, observedRoot, boundedGoal), "bounded prediction passes the same contact rule");
        var outward = overlap with { Y = 44.902973f };
        Expect(LimitPrediction(overlap, overlap, outward) == outward, "observed retreat remains native");
        Expect(LimitPrediction(overlap, overlap, full).Y == overlap.Y, "existing overlap cannot deepen or snap outward");
        Expect(LimitPrediction(origin, origin, full with { Z = 4f }).Y == full.Y, "another floor keeps the engine request");
        var early = observedRoot with { Y = 45.65f };
        Expect(!RootNear(early) && InTrialApproach(early), "trial can attest ahead of an existing drive leg");
        var edgeA = new Vector3(140f, 44f, 4.2f);
        var edgeB = new Vector3(143.22f, 44f, 4.2f);
        var floor = new Vector3(141f, 45f, 4.2f);
        var wall = new Vector3(142f, 44f, 7.2f);
        Expect(ExpectedEdge(edgeB, edgeA, floor, wall), "winding-independent live edge");
        Expect(!ExpectedEdge(edgeA, edgeB, floor with { Y = 43f }, wall), "wrong walk side");
        Expect(!ExpectedEdge(edgeA, edgeB, floor, wall with { Y = 45f }), "nonvertical fixture");
        Expect(!ExpectedEdge(edgeA, edgeB with { X = 143f }, floor, wall), "different edge length");
        Console.WriteLine("WCS_CLEARANCE_SELFCHECK_PASS");
    }

    private static void Expect(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException($"Peninsula clearance: {label}");
    }
}
