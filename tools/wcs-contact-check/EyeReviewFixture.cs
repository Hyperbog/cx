using System;
using System.Numerics;
using CX.Services.Camera;

internal static class EyeReviewFixture
{
    internal static void Check()
    {
        int checks = 0;
        void Expect(bool ok, string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Eye review: " + label);
        }
        var actor = new Vector3(10, 20, 4);
        var aim = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        var fallback = new FirstPersonEyePose(actor + Vector3.UnitZ * 1.65f, aim);
        var eye = new FirstPersonEyePose(actor + new Vector3(0, .13f, 1.78f), aim);
        EyeRunEvidence Run(string? name, float weight = 1f, bool fading = false,
            bool overlay = false, bool queued = false) =>
            EyeStateReview.ClassifyRun(name, .2f, weight, 1f, 1f, fading, overlay, queued);
        EyeReview Review(EyeRunEvidence runs, bool tracked = true, bool dialog = false) =>
            EyeStateReview.Evaluate(actor, eye, fallback, tracked, dialog, runs);
        Expect(default(EyeReview).Kind == EyeReviewKind.StandDown &&
            default(EyeReview).Candidate == null, "default cannot authorize");
        foreach (string clip in new[] { "walk", "run", "pause1", "walkdead", "2hslashl", "cwalkb", "custom" })
        {
            Expect(Run(clip) == EyeRunEvidence.None, "no exceptional name: " + clip);
            Expect(Review(Run(clip)).Candidate == eye, "ordinary candidate, not proof");
        }
        foreach (string clip in new[] { "appear", "DISAPPEAR", "disappearlp", "kdbck",
            "kdbckps", "kdbckdmg", "kdbckdie", "gutokdb", "gustandb", "kdfnt",
            "kdfntps", "kdfntdmg", "kdfntdie", "gutokdf", "gustandf", "deadfnt", "deadbck" })
        {
            var r = Review(Run("walk") | Run(clip, .01f, true, true));
            Expect(r.Kind == EyeReviewKind.StandDown && r.Candidate == null &&
                r.Reasons.HasFlag(EyeReviewReason.ExceptionalClip), "exceptional overlay: " + clip);
            Expect(Run(clip, queued: true) == EyeRunEvidence.Queued, "queued is not active");
        }
        Expect(Run("appear", 0f).HasFlag(EyeRunEvidence.Appearance), "zero blend may enter");
        Expect(Run("run", .5f, true, true) == (EyeRunEvidence.Transition | EyeRunEvidence.Overlay), "blend flags");
        Expect(Review(EyeRunEvidence.Transition | EyeRunEvidence.Overlay).Kind ==
            EyeReviewKind.ReviewAnimated, "transition requires later proof, not a clamp");
        Expect(Review(EyeRunEvidence.Unavailable).Candidate == fallback, "unobserved run fallback request");
        Expect(Review(Run(null)).Kind == EyeReviewKind.ReviewFallback, "missing run");
        Expect(Review(Run("walk", float.NaN)).Kind == EyeReviewKind.ReviewFallback, "nonfinite weight");
        Expect(Review(Run("walk", 1.01f)).Kind == EyeReviewKind.ReviewFallback, "out of range weight");
        Expect(Review(EyeRunEvidence.None, tracked: false).Candidate == fallback, "rig not tracked");
        Expect(Review(EyeRunEvidence.None, dialog: true).Candidate == null, "dialog stand-down");
        var bad = eye with { Position = new Vector3(0, 0, float.NaN) };
        Expect(EyeStateReview.Evaluate(actor, bad, fallback, true, false, 0).Candidate == fallback,
            "invalid final eye after jump");
        Expect(EyeStateReview.Evaluate(actor, eye with { Rotation = new(0, 0, 0, 2) },
            fallback, true, false, 0).Kind == EyeReviewKind.ReviewFallback, "nonunit quaternion");
        Expect(EyeStateReview.Evaluate(actor, bad, bad, false, false, 0).Candidate == null,
            "invalid fallback cannot be a candidate");
        Expect(EyeStateReview.Evaluate(new(float.NaN, 0, 0), eye, fallback, true, false, 0).Candidate == null,
            "invalid native actor");
        // No universal excursion threshold: even extreme valid geometry is only
        // a review candidate; model-specific continuous clearance must decide.
        var far = eye with { Position = actor + Vector3.UnitZ * 22 };
        Expect(EyeStateReview.Evaluate(actor, far, fallback, true, false, 0).Candidate == far,
            "no invented displacement cap");
        Console.WriteLine($"EFP_EYE_REVIEW_SELFCHECK_PASS ({checks} assertions)");
    }
}
