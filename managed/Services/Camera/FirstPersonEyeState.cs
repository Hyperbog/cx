using System;
using System.Numerics;

namespace CX.Services.Camera;

/// <summary>Pose values, not evidence of world clearance.</summary>
internal readonly record struct FirstPersonEyePose(Vector3 Position, Quaternion Rotation)
{
    internal static bool IsFinite(Vector3 p, Quaternion q) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) &&
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W) &&
        float.IsFinite(q.LengthSquared()) && q.LengthSquared() > 0.5f;

    internal static bool TryVerticalFov(float horizontal, float aspect, out float vertical)
    {
        const float deg = MathF.PI / 180f;
        vertical = float.NaN;
        if (!(horizontal > 0f && horizontal < 180f && aspect > 0f) || !float.IsFinite(aspect)) return false;
        vertical = MathF.Atan2(MathF.Tan(horizontal * deg * 0.5f), aspect) * (2f / deg);
        return vertical > 0f && vertical < 180f;
    }
}

internal readonly record struct DesiredDrivingEye(FirstPersonEyePose Pose, bool Tracked, EyeReview Review);

/// <summary>Immutable legacy publication intent. Null lens preserves the existing
/// view angle. Neither pose nor lens intent certifies a complete projection or
/// a collision-free sweep; the actual renderer view may differ.</summary>
internal readonly record struct LegacyEyePublication(FirstPersonEyePose Pose, float? VerticalFov);
