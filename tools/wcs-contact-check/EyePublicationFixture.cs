using System;
using System.Numerics;
using CX.Services.Camera;

internal static class EyePublicationFixture
{
    internal static void Check()
    {
        int checks = 0;
        void Expect(bool ok, string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Eye publication: " + label);
        }
        Vector3 p = new(10, 20, 5.75f);
        Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        var desired = new DesiredDrivingEye(new(p, q), true, default);
        var frozen = new LegacyEyePublication(desired.Pose, 60f);
        desired = new(new(p + Vector3.UnitX, Quaternion.Identity), false, default);
        Expect(frozen.Pose.Position == p && frozen.Pose.Rotation == q, "publication by value");
        Expect(frozen.VerticalFov == 60f, "lens intent by value");
        Expect(new LegacyEyePublication(frozen.Pose, null).VerticalFov == null, "preserve old lens");
        Expect(FirstPersonEyePose.IsFinite(p, q), "valid pose");
        Expect(!FirstPersonEyePose.IsFinite(new(float.NaN, 0, 0), q), "invalid position");
        Expect(!FirstPersonEyePose.IsFinite(p, default), "zero quaternion");
        Expect(!FirstPersonEyePose.IsFinite(p, new(float.MaxValue, 0, 0, 1)), "overflow quaternion");
        foreach (float h in new[] { 60f, 90f, 93f, 120f })
        foreach (float aspect in new[] { 9f/16f, 1f, 4f/3f, 16f/9f, 32f/9f })
        {
            Expect(FirstPersonEyePose.TryVerticalFov(h, aspect, out float v), "valid lens intent");
            double recovered = 2 * Math.Atan(Math.Tan(v * Math.PI / 360) * aspect) * 180 / Math.PI;
            Expect(Math.Abs(recovered - h) < .0001, "horizontal angle round-trip");
        }
        foreach (float aspect in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Expect(!FirstPersonEyePose.TryVerticalFov(93f, aspect, out _), "invalid aspect");
        foreach (float h in new[] { 0f, 180f, -1f, float.NaN, float.PositiveInfinity })
            Expect(!FirstPersonEyePose.TryVerticalFov(h, 16f/9f, out _), "invalid horizontal lens");
        Console.WriteLine($"EFP_EYE_PUBLICATION_SELFCHECK_PASS ({checks} assertions)");
    }
}
