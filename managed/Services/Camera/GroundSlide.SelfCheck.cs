using System;
using System.Numerics;
using CX.Framework;

namespace CX.Services.Camera;

internal static partial class GroundSlide
{
    // Analytic solid boundaries are the oracle for the binary sweep, with
    // two planes for a corner and an expanded disc for a creature.
    private readonly record struct Planes(Vector2 Normal, float Gap,
                                          Vector2 Other = default) : ISweep
    {
        public GroundProbe Probe(Vector2 delta)=>Clear(delta)?GroundProbe.Clear:GroundProbe.Blocked;
        public bool Clear(Vector2 delta) =>
            Vector2.Dot(delta, Normal) <= Gap &&
            (Other == Vector2.Zero || Vector2.Dot(delta, Other) <= 0f);
    }

    private readonly record struct Disc(Vector2 Centre, float Radius) : ISweep
    {
        public GroundProbe Probe(Vector2 delta)=>Clear(delta)?GroundProbe.Clear:GroundProbe.Blocked;
        public bool Clear(Vector2 delta)
        {
            float t = Math.Clamp(Vector2.Dot(Centre, delta) / delta.LengthSquared(), 0f, 1f);
            return Vector2.DistanceSquared(Centre, delta * t) >= Radius * Radius;
        }
    }

    internal static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log, "GroundSlide.SelfCheck");
        var wall = new Planes(Vector2.UnitX, 0f);
        Vector2 wish = new(0.06f, 0.08f);
        Vector2 slide = ResolveBlocked(wish, wall);
        check.Expect(wall.Clear(slide) && MathF.Abs(slide.X) < 0.002f &&
                     MathF.Abs(slide.Y - 0.08f) < 0.002f, "oblique wall preserves the requested tangent");
        check.Expect(ResolveBlocked(new(0.1f, 0f), wall) == Vector2.Zero, "direct contact stops");
        Vector2 approach = ResolveBlocked(new(0.1f, 0f), new Planes(Vector2.UnitX, 0.02f));
        check.Expect(approach.Y == 0f && approach.X >= 0.018f && approach.X <= 0.02f,
                     "direct approach may advance up to contact without turning");
        var angled = new Planes(Vector2.Normalize(new(1f, 1f)), 0f);
        slide = ResolveBlocked(new(0.1f, 0f), angled);
        check.Expect(angled.Clear(slide) && Vector2.Distance(slide, new(0.05f, -0.05f)) < 0.002f,
                     "a single input direction slides along an oblique face");
        var angledApproach = new Planes(Vector2.Normalize(new(1f, 1f)), 0.03f);
        Vector2 beforeContact = ResolveBlocked(new(0.1f, 0f), angledApproach);
        check.Expect(angledApproach.Clear(beforeContact) && beforeContact.Y == 0f &&
                     beforeContact.X >= 0.04f && beforeContact.X <= 0.043f,
                     "approach a nearby oblique obstacle in the requested direction first");
        var remainingPlane = angledApproach with
        {
            Gap = angledApproach.Gap - Vector2.Dot(beforeContact, angledApproach.Normal)
        };
        Vector2 atContact = ResolveBlocked(new(0.1f, 0f), remainingPlane);
        check.Expect(remainingPlane.Clear(atContact) && atContact.X > 0.045f && atContact.Y < -0.045f,
                     "once at the obstacle, continue along the tested tangent");
        check.Expect(ResolveBlocked(new(0.1f, 0f), remainingPlane, allowTangent: false) == Vector2.Zero &&
                     ResolveBlocked(new(0.1f, 0f), angledApproach, allowTangent: false) == beforeContact,
                     "without terrain elevation, only a prefix of the original path may be used");
        var corner = new Planes(Vector2.UnitX, 0f, Vector2.UnitY);
        check.Expect(ResolveBlocked(wish, corner) == Vector2.Zero && corner.Clear(-wish),
                     "inward corner stops and the reversed wish is clear");
        foreach (float radius in new[] { 0.25f, 0.7f })
        {
            var npc = new Disc(new(radius, 0f), radius);
            Vector2 direct = ResolveBlocked(new(0.1f, 0f), npc);
            slide = ResolveBlocked(wish, npc);
            check.Expect(direct == Vector2.Zero && npc.Clear(slide) && slide.Y > 0.07f,
                         "creature contact stops head-on and allows an oblique tangent");
        }
        check.Expect(ResolveBlocked(new(float.NaN, 0f), wall) == Vector2.Zero, "invalid displacement does not slide");
        log.Info(check.Ok ? "GroundSlide.SelfCheck: passed" : "GroundSlide.SelfCheck: FAILED");
    }
}
