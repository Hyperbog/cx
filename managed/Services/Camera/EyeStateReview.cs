using System;
using System.Numerics;

namespace CX.Services.Camera;

[Flags]
internal enum EyeRunEvidence
{
    None = 0, Unavailable = 1, InvalidRun = 2, Appearance = 4, Incapacitated = 8,
    Transition = 16, Overlay = 32, Queued = 64
}

internal enum EyeReviewKind { StandDown, ReviewAnimated, ReviewFallback }

[Flags]
internal enum EyeReviewReason
{
    None = 0, Dialog = 1, ExceptionalClip = 2, InvalidActor = 4,
    RigNotTracked = 8, InvalidPose = 16, MissingRunEvidence = 32, InvalidFallback = 64
}

/// <summary>A candidate for subsequent clearance review, never an authorization.
/// StandDown carries no pose. Default is deliberately not an animated candidate.</summary>
internal readonly record struct EyeReview(EyeReviewKind Kind, FirstPersonEyePose? Candidate,
    EyeRunEvidence Runs, EyeReviewReason Reasons);

internal static class EyeStateReview
{
    // These are observed names in the supplied original chain, not native
    // animation IDs or a certification of a particular model's controllers.
    internal static EyeRunEvidence ClassifyRun(string? name, float time, float weight,
        float rate, float scale, bool fading, bool overlay, bool queued)
    {
        if (queued) return EyeRunEvidence.Queued;
        EyeRunEvidence evidence = EyeRunEvidence.None;
        if (string.IsNullOrEmpty(name) || !float.IsFinite(time) || !float.IsFinite(rate) ||
            !float.IsFinite(scale) || !float.IsFinite(weight) || weight < 0f || weight > 1f)
            evidence |= EyeRunEvidence.InvalidRun;
        if (fading || weight < 1f) evidence |= EyeRunEvidence.Transition;
        if (overlay) evidence |= EyeRunEvidence.Overlay;
        // All nonqueued runs count, even at zero blend: they may contribute next.
        if (name != null)
        {
            // Model animation names are case-insensitive; avoid allocating lowercase strings.
            ReadOnlySpan<char> n = name.AsSpan();
            if (Is(n, "appear") || Is(n, "disappear") || Is(n, "disappearlp"))
                evidence |= EyeRunEvidence.Appearance;
            if (Is(n, "kdbck") || Is(n, "kdbckps") || Is(n, "kdbckdmg") ||
                Is(n, "kdbckdie") || Is(n, "gutokdb") || Is(n, "gustandb") ||
                Is(n, "kdfnt") || Is(n, "kdfntps") || Is(n, "kdfntdmg") ||
                Is(n, "kdfntdie") || Is(n, "gutokdf") || Is(n, "gustandf") ||
                Is(n, "deadfnt") || Is(n, "deadbck"))
                evidence |= EyeRunEvidence.Incapacitated;
        }
        return evidence;
    }

    private static bool Is(ReadOnlySpan<char> a, string b) =>
        a.Equals(b.AsSpan(), StringComparison.OrdinalIgnoreCase);

    private static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    // A numeric eligibility check only; preserve legacy arithmetic, do not
    // normalize corrupt input or interpret this tolerance as spatial clearance.
    internal static bool ValidCandidate(FirstPersonEyePose pose) =>
        FirstPersonEyePose.IsFinite(pose.Position, pose.Rotation) &&
        MathF.Abs(pose.Rotation.LengthSquared() - 1f) <= 0.001f;

    internal static EyeReview Evaluate(Vector3 actor, FirstPersonEyePose desired,
        FirstPersonEyePose fallback, bool tracked, bool dialog, EyeRunEvidence runs)
    {
        EyeReviewReason reason = EyeReviewReason.None;
        if (dialog) reason |= EyeReviewReason.Dialog;
        if (!Finite(actor)) reason |= EyeReviewReason.InvalidActor;
        if ((runs & (EyeRunEvidence.Appearance | EyeRunEvidence.Incapacitated)) != 0)
            reason |= EyeReviewReason.ExceptionalClip;
        if ((runs & (EyeRunEvidence.Unavailable | EyeRunEvidence.InvalidRun)) != 0)
            reason |= EyeReviewReason.MissingRunEvidence;
        if (!tracked) reason |= EyeReviewReason.RigNotTracked;
        if (!ValidCandidate(desired)) reason |= EyeReviewReason.InvalidPose;

        if ((reason & (EyeReviewReason.Dialog | EyeReviewReason.InvalidActor |
                       EyeReviewReason.ExceptionalClip)) != 0)
            return new(EyeReviewKind.StandDown, null, runs, reason);
        if (reason == EyeReviewReason.None)
            return new(EyeReviewKind.ReviewAnimated, desired, runs, reason);
        return ValidCandidate(fallback)
            ? new(EyeReviewKind.ReviewFallback, fallback, runs, reason)
            : new(EyeReviewKind.StandDown, null, runs, reason | EyeReviewReason.InvalidFallback);
    }
}
