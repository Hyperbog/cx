using System.Numerics;
using CX.Framework;
using static CX.Services.Camera.JumpGroundAudit;

namespace CX.Services.Camera;

internal static partial class JumpGroundValidation
{
    internal static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log);
        // fe17c6d6 gameplay capture, dump 1, walks 69 and 70. Native returned
        // an airborne echo 33.8 mm from the last actual flat support.
        var flat = new TerrainObservation("walkmesh_hit", new(151.606354f, 46.569412f, 4.197801f),
            Vector3.UnitZ, 4, 25743, 17, 12);
        var oldFlat = flat with { Point = new(151.572723f, 46.565807f, 4.197801f) };
        var echo = Classify(new(151.606339f, 46.569393f, 4.958117f), flat.Point with { Z = 4.946120f },
            new(151.606339f, 46.569393f), XY(oldFlat.Point), 4.958117f, 4.197801f, -2.114582f,
            false, false, true, true, flat, oldFlat);
        check.Expect(echo == Decision.RetainSupport, "flat native echo keeps the last verified floor");

        // Dump 2, first post-launch sample was 1.6 mm away from takeoff.
        // Use the launch XY and the height of its horizontal triangle.
        var launch = new Vector3(151.211700f, 46.561058f, 4.455736f);
        var launchFace = flat with { Point = launch with { Z = 4.197801f } };
        check.Expect(UnsettledRetry(launch, flat, launchFace), "relaunch over the failed face is deferred");
        check.Expect(!UnsettledRetry(launchFace.Point, flat, launchFace), "settled retry is allowed");
        check.Expect(!UnsettledRetry(launch, flat, launchFace with { Part = 25744 }),
            "a different layer does not inherit the abort");
        check.Expect(!Candidate(new(150.841553f, 46.694672f, 5.068483f),
            new(150.841202f, 46.694672f, 4.681513f), 5.068483f, 4.836167f, 2.907887f, false, false),
            "dump 2 final slope rejection is still enforced");

        // Dump 3, walks 164 and 165. The triangle falls 20.546 mm along the step.
        var hill = new TerrainObservation("walkmesh_hit", new(94.853775f, 85.481743f, 1.759129f),
            new(0, .447214f, .894427f), 4, 28807, 9, 12);
        var oldHill = hill with { Point = new(94.850105f, 85.440651f, 1.779674f) };
        Vector3 pre = new(94.851036f, 85.451065f, 1.759616f);
        Decision Contact(TerrainObservation prior, bool local = true, bool walkable = true,
            bool refused = false) => Classify(pre, hill.Point, XY(pre), XY(oldHill.Point), pre.Z,
                1.779675f, -9.246099f, refused, true, local, walkable, hill, prior);
        check.Expect(Contact(oldHill) == Decision.ConfirmContact, "native downhill contact follows signed plane");
        check.Expect(Contact(oldHill, local: false) == Decision.Legacy, "nonlocal native correction");
        check.Expect(Contact(oldHill, walkable: false) == Decision.Legacy, "nonwalkable material");
        check.Expect(Contact(oldHill, refused: true) == Decision.Legacy, "refused step");
        foreach (var other in new[] { default, oldHill with { Status = "miss" },
            oldHill with { Part = 28808 }, oldHill with { Face = 10 },
            oldHill with { Scene = 13 }, oldHill with { Surface = 5 },
            oldHill with { Point = oldHill.Point + Vector3.UnitZ },
            oldHill with { Point = oldHill.Point + Vector3.UnitX } })
            check.Expect(Contact(other) == Decision.Legacy, "missing, displaced or disconnected prior support");
        var reversedNormal = hill with { Normal = new(0, -.447214f, .894427f) };
        check.Expect(!Continuous(XY(oldHill.Point), oldHill.Point.Z, oldHill, reversedNormal),
            "matching slope magnitude with the wrong direction fails");
        check.Expect(Continuous(XY(hill.Point), hill.Point.Z, hill, oldHill),
            "the signed plane also corroborates uphill travel");
        check.Expect(!Continuous(XY(hill.Point), hill.Point.Z, hill,
            hill with { Point = hill.Point + Vector3.UnitX }), "long same-face traversal fails");
        log.Info(check.Ok ? "JumpGroundValidation.SelfCheck: passed" : "JumpGroundValidation.SelfCheck: FAILED");
    }
}
