using System;
using System.Numerics;
using CX.Services.Camera;

internal static class RigEyeFixture
{
    internal static void Check()
    {
        int checks = 0;
        void Expect(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Rig eye: " + name);
        }
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.00003f;
        Quaternion north = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Vector3 head = new(10, 20, 5.75f);
        Expect(RigEyeMath.TryDirect(head, Quaternion.Identity, north, .13f, .03f, out var eye)
            && Near(eye, new(10, 20.13f, 5.78f)), "direct north");
        Expect(RigEyeMath.TryDirect(head, Quaternion.Identity, Quaternion.Identity, .13f, .03f, out var vertical)
            && Near(vertical, eye), "vertical aim uses horizontal root forward");
        Expect(!RigEyeMath.TryDirect(new(float.NaN, 0, 0), Quaternion.Identity, north, .13f, .03f, out _),
            "invalid head");
        Expect(!RigEyeMath.TryAdvance(head, head, Quaternion.Identity, .13f, out _), "vertical advance bypass");
        Expect(!RigEyeMath.TryAdvance(head + new Vector3(0, 2, 0), head, north, .13f, out _), "stale head");
        Expect(RigEyeMath.TryAdvance(head - Vector3.UnitY, head, north, .13f, out var capped)
            && Near(capped, head - Vector3.UnitY * .65f), "advance cap");
        Expect(!RigEyeMath.TryAdvance(head + Vector3.UnitY * .2f, head, north, .13f, out _), "already clear");

        // Different rig heights, body yaw, view yaw and pitch; head positions are
        // synthetic inputs, not measured bounds or proof of a live rig.
        foreach (float h in new[] { 1.1f, 1.7531f, 2.15f })
        foreach (int body in new[] { 0, 37, 123 })
        foreach (int yaw in new[] { 0, 49, 180, 311 })
        foreach (int pitch in new[] { 20, 90, 160 })
        {
            Quaternion root = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, body * MathF.PI / 180);
            Quaternion aim = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw * MathF.PI / 180)
                           * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * MathF.PI / 180);
            Vector3 p = Vector3.Transform(new Vector3(.07f, -.03f, h), root);
            float y = yaw * MathF.PI / 180;
            Vector3 forward = new(-MathF.Sin(y), MathF.Cos(y), 0);
            Expect(RigEyeMath.TryDirect(p, root, aim, .13f, .03f, out var result)
                && Near(result, p + forward * .13f + Vector3.UnitZ * .03f), "aim-relative eye");
            Vector3 delta = new(30, -20, 4);
            Expect(RigEyeMath.TryDirect(p + delta, root, aim, .13f, .03f, out var moved)
                && Near(moved, result + delta), "world translation applied once");
            Vector3 original = result;
            Quaternion q = aim;
            Vector3 local = new(.026f, .065f, .032f);
            Vector3 look = Vector3.Transform(-Vector3.UnitZ, aim);
            RigEyeMath.ApplyCombat(ref result, ref q, local, root, .05f, .022f, true);
            Expect(Near(result, original + Vector3.Transform(local, root) + look * .05f), "combat displacement");
            Expect(Near(Vector3.Transform(-Vector3.UnitZ, q), look), "roll preserves aim");
            q = aim;
            RigEyeMath.ApplyCombat(ref result, ref q, Vector3.Zero, root, 0, .022f, false);
            Expect(q == aim, "roll disabled");
        }

        var jump = new JumpEyeHeight();
        Expect(MathF.Abs(jump.Resolve(4, 5.75f, false, .016f) - 5.75f) < 1e-6f, "ground eye");
        Expect(MathF.Abs(jump.Resolve(5, 6.2f, true, .016f) - 6.75f) < 1e-6f, "airborne root height once");
        Expect(MathF.Abs(jump.Resolve(4, 5.5f, false, .016f) - 5.75f) < 1e-6f, "landing starts continuous");
        Expect(MathF.Abs(jump.Resolve(4, 5.5f, false, .22f) - 5.5f) < 1e-6f, "landing settles");
        Console.WriteLine($"EFP_RIG_EYE_SELFCHECK_PASS ({checks} assertions)");
    }
}
