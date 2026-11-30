using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class FiniteWallFixture
{
    internal static void Check()
    {
        // The triangle covers X >= 0, Z >= 0, X + Z <= 1 on Y = 0.
        Expect(FiniteWallFace.TryCreate(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, out var wall));
        Expect(wall.Normal == Vector3.UnitY);
        Expect(wall.Covers(new(.25f, -.03f, .25f)) && Near(wall.Distance(new(.25f, -.03f, .25f)), -.03f));
        Expect(!wall.Covers(new(.8f, -.03f, .8f)));
        Expect(!FiniteWallFace.TryCreate(Vector3.Zero, Vector3.UnitX, 2 * Vector3.UnitX, out _));

        // An outer corner is behind the plane, but every overlapping near point is in front.
        Vector3[] quad = [new(.25f,.1f,.1f), new(2,-.1f,.1f), new(2,-.1f,.3f), new(.25f,.1f,.3f)];
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        Expect(wall.ClipNear(quad, ref min, ref max) && min > .025f && Near(max, .1f));

        // Both signs are within the finite triangle.
        quad = [new(.1f,.05f,.1f), new(.3f,-.02f,.1f), new(.3f,-.02f,.3f), new(.1f,.05f,.3f)];
        min = float.PositiveInfinity; max = float.NegativeInfinity;
        Expect(wall.ClipNear(quad, ref min, ref max) && Near(min, -.02f) && Near(max, .05f));
        for (int i = 0; i < quad.Length; i++) quad[i].X += 2;
        Expect(!wall.ClipNear(quad, ref min, ref max));

        // Hand construction: near NDC Z = 1 maps to Z = -0.1 with x/y extent 0.1.
        var vp = new Matrix4x4(1,0,0,0, 0,1,0,0, 0,0,0,-1, 0,0,.1f,0);
        Expect(FiniteWallFace.NearQuad(vp, quad));
        Expect(Vector3.Distance(quad[0], new(-.1f,-.1f,-.1f)) < .00001f &&
               Vector3.Distance(quad[2], new(.1f,.1f,-.1f)) < .00001f);
        Expect(!FiniteWallFace.NearQuad(default, quad));
        // The unmodified renderer snapshot uses GL clip depth [-1,+1].
        const float n=.1f, f=100f;
        var gl = new Matrix4x4(.5f,0,0,0, 0,1,0,0, 0,0,-(f+n)/(f-n),-1, 0,0,-2*f*n/(f-n),0);
        Expect(FiniteWallFace.NearQuad(gl,-1f,quad));
        Expect(Vector3.Distance(quad[0],new(-.2f,-.1f,-.1f))<.00001f &&
               Vector3.Distance(quad[2],new(.2f,.1f,-.1f))<.00001f);
        Expect(!FiniteWallFace.NearQuad(gl,-1f,quad.AsSpan(0,3)));
        Console.WriteLine("WCS_FINITE_WALL_SELFCHECK_PASS");
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < .00001f;

    private static void Expect(bool pass)
    {
        if (!pass) throw new InvalidOperationException("Finite wall fixture failed");
    }
}
