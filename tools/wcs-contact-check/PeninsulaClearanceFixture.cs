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
