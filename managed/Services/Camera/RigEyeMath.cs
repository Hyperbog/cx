using System;
using System.Numerics;

namespace CX.Services.Camera;

/// <summary>Pure first-person eye placement primitives. These produce a desired
/// pose, not a collision certificate. No actor, renderer or animation writes.</summary>
internal static class RigEyeMath
{
    private static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    internal static bool TryDirect(Vector3 head, Quaternion rootRotation, Quaternion aim,
                                   float forward, float up, out Vector3 eye)
    {
        eye = default;
        Vector3 f = Vector3.Transform(-Vector3.UnitZ, aim);
        f.Z = 0f;
        if (f.LengthSquared() < 0.001f) f = Vector3.Transform(Vector3.UnitY, rootRotation);
        f.Z = 0f;
        if (!Finite(f) || f.LengthSquared() < 0.001f) return false;
        f = Vector3.Normalize(f);
        eye = head + f * forward + Vector3.UnitZ * up;
        return Finite(eye);
    }

    // Preserve existing torso motion, lunge push and optional local roll.
    internal static void ApplyCombat(ref Vector3 eye, ref Quaternion aim,
        Vector3 offset, Quaternion rootRotation, float push, float roll, bool allowRoll)
    {
        Vector3 look = Vector3.Transform(-Vector3.UnitZ, aim);
        eye += Vector3.Transform(offset, rootRotation) + look * push;
        if (allowRoll && MathF.Abs(roll) > 1e-6f)
            aim = Quaternion.Normalize(aim * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll));
    }

    // Presentation-only advance, not world or body collision clearance.
    internal static bool TryAdvance(Vector3 eye, Vector3 head, Quaternion aim,
                                    float forward, out Vector3 advanced)
    {
        advanced = eye;
        if (!Finite(eye) || !Finite(head) || Vector3.DistanceSquared(eye, head) > 1.75f * 1.75f)
            return false;
        Vector3 f = Vector3.Transform(-Vector3.UnitZ, aim);
        f.Z = 0f;
        if (!Finite(f) || f.LengthSquared() < 0.01f) return false;
        f = Vector3.Normalize(f);
        float shortfall = forward - Vector3.Dot(eye - head, f);
        if (!(shortfall > 0f)) return false;
        advanced = eye + f * MathF.Min(shortfall, 0.35f);
        return Finite(advanced);
    }
}
