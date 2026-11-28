using System;
using System.Numerics;

namespace CX.Services.Camera;

/// <summary>Resolves one blocked ground wish using only native sweep verdicts.</summary>
internal static partial class GroundSlide
{
    internal interface ISweep
    {
        bool Clear(Vector2 delta);
    }

    private const float MinStep = 0.003f;
    private const float AngleStep = MathF.PI / 12f;
    private const float TieAngle = MathF.PI / 60f;

    // Each side is bracketed independently. Equal angles give no evidence
    // for choosing a side (for example, facing the centre of a creature).
    internal static Vector2 ResolveBlocked<T>(Vector2 wish, T sweep, bool allowTangent = true)
        where T : struct, ISweep
    {
        float length = wish.Length();
        if (!float.IsFinite(length) || length <= MinStep) return Vector2.Zero;

        // One native waypoint can represent one straight segment. Spend
        // the first step approaching contact and solve the tangent from the
        // new origin, so a nearby wall cannot cause premature sidestepping.
        float low = 0f, high = 1f;
        for (int i = 0; i < 6; i++)
        {
            float middle = (low + high) * 0.5f;
            if (sweep.Clear(wish * middle)) low = middle;
            else high = middle;
        }
        if (length * low > MinStep) return wish * low;
        if (!allowTangent) return Vector2.Zero;

        float left = FirstClearAngle(wish, 1, sweep);
        float right = FirstClearAngle(wish, -1, sweep);
        if (MathF.Abs(left - right) <= TieAngle) return Vector2.Zero;
        float angle = left < right ? left : -right;
        Vector2 tangent = Rotate(wish, angle) * MathF.Cos(angle);
        return tangent.LengthSquared() > MinStep * MinStep && sweep.Clear(tangent)
            ? tangent : Vector2.Zero;
    }

    private static float FirstClearAngle<T>(Vector2 wish, int side, T sweep) where T : struct, ISweep
    {
        float outside = 0f;
        // Probe the same length on either side so shortening alone cannot
        // make one heading look like a valid tangent.
        for (int i = 1; i <= 6; i++)
        {
            float inside = i * AngleStep;
            if (sweep.Clear(Rotate(wish, side * inside)))
            {
                for (int j = 0; j < 4; j++)
                {
                    float middle = (outside + inside) * 0.5f;
                    if (sweep.Clear(Rotate(wish, side * middle))) inside = middle;
                    else outside = middle;
                }
                return inside;
            }
            outside = inside;
        }
        return MathF.PI * 0.5f;
    }

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        return new(cos * v.X - sin * v.Y, sin * v.X + cos * v.Y);
    }
}
