#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct FiniteWallFace(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)
{
    private const float EdgeTolerance = .0001f;

    internal static bool TryCreate(Vector3 a, Vector3 b, Vector3 c, out FiniteWallFace face)
    {
        face = default;
        Vector3 area = Vector3.Cross(b - a, c - a);
        float length = area.Length();
        if (!float.IsFinite(length) || length < 1e-6f) return false;
        Vector3 normal = area / length;
        // The approach to this facade is from +Y.
        face = normal.Y < 0f ? new(a, c, b, -normal) : new(a, b, c, normal);
        return true;
    }

    private float EdgeDistance(Vector3 a, Vector3 b, Vector3 p) =>
        Vector3.Dot(Vector3.Cross(b - a, p - a), Normal) / Vector3.Distance(a, b);

    internal bool Covers(Vector3 p) => EdgeDistance(A, B, p) >= -EdgeTolerance &&
        EdgeDistance(B, C, p) >= -EdgeTolerance && EdgeDistance(C, A, p) >= -EdgeTolerance;

    internal float Distance(Vector3 p) => Vector3.Dot(p - A, Normal);

    // Clip the near quad's wall projection to the finite triangle. Keep the
    // original 3D coordinates so the clipped distances still have meaning.
    internal bool ClipNear(ReadOnlySpan<Vector3> quad, ref float min, ref float max)
    {
        Span<Vector3> a = stackalloc Vector3[8];
        Span<Vector3> b = stackalloc Vector3[8];
        quad.CopyTo(a);
        int count = ClipEdge(a[..4], b, A, B);
        count = ClipEdge(b[..count], a, B, C);
        count = ClipEdge(a[..count], b, C, A);
        foreach (Vector3 p in b[..count])
        {
            float d = Distance(p);
            min = Math.Min(min, d);
            max = Math.Max(max, d);
        }
        return count != 0;
    }

    private int ClipEdge(ReadOnlySpan<Vector3> input, Span<Vector3> output, Vector3 a, Vector3 b)
    {
        if (input.IsEmpty) return 0;
        Vector3 prev = input[^1];
        float prior = EdgeDistance(a, b, prev) + EdgeTolerance;
        int n = 0;
        foreach (Vector3 next in input)
        {
            float distance = EdgeDistance(a, b, next) + EdgeTolerance;
            if ((distance >= 0f) != (prior >= 0f))
                output[n++] = Vector3.Lerp(prev, next, prior / (prior - distance));
            if (distance >= 0f) output[n++] = next;
            prev = next;
            prior = distance;
        }
        return n;
    }

    // The main Vulkan pass has already folded OpenGL depth to reversed [0, 1].
    internal static bool NearQuad(in Matrix4x4 viewProjection, Span<Vector3> result)
        => NearQuad(viewProjection, 1f, result);

    // RenderSnapshot still carries the pre-jitter OpenGL projection (near=-1).
    internal static bool NearQuad(in Matrix4x4 viewProjection, float nearDepth, Span<Vector3> result)
    {
        if (result.Length < 4 || !float.IsFinite(nearDepth) ||
            !Matrix4x4.Invert(viewProjection, out Matrix4x4 inverse)) return false;
        for (int i = 0; i < 4; i++)
        {
            var h = Vector4.Transform(new Vector4(i is 0 or 3 ? -1f : 1f, i < 2 ? -1f : 1f, nearDepth, 1f), inverse);
            if (!float.IsFinite(h.W) || Math.Abs(h.W) < 1e-6f) return false;
            result[i] = new Vector3(h.X, h.Y, h.Z) / h.W;
            if (!Finite(result[i])) return false;
        }
        return true;
    }

    internal static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);
}
#endif
