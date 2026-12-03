#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum DynamicReserveKind { Unknown, ClearReference, PotentialContact }

// Only the explicit linear-vertex path is supported. This is not a claim
// about NWN door interpolation, bones, attachment chains or skinning.
// A fixed barycentric combination of the three corresponding vertices
// moves by at most the maximum vertex displacement. The start triangle
// expanded by that radius encloses the entire declared moving triangle.
internal static class CameraDynamicReserve
{
    private static double Up(double x) => Math.BitIncrement(x);

    private static double Displacement(Vector3 a,Vector3 b)
    {
        // L1 norm is a conservative upper bound on Euclidean displacement.
        // Outward rounding covers subtraction and addition of float inputs.
        double x=Up(Math.Abs((double)a.X-b.X));
        double y=Up(Math.Abs((double)a.Y-b.Y));
        double z=Up(Math.Abs((double)a.Z-b.Z));
        return Up(Up(x+y)+z);
    }

    internal static DynamicReserveKind ReviewLinearVertices(Vector3 eyeStart,Vector3 eyeEnd,
        double radius,in MotionTriangle start,in MotionTriangle end)
    {
        // Require valid geometry at both samples, even when a reserve would
        // report contact. No inferred correspondence from nearest vertices.
        if (CameraSphere.Sweep(eyeStart,eyeEnd,radius,start,out _)==EnvelopeContact.Invalid ||
            CameraSphere.Sweep(eyeStart,eyeEnd,radius,end,out _)==EnvelopeContact.Invalid)
            return DynamicReserveKind.Unknown;
        double displacement=Math.Max(Displacement(start.A,end.A),
            Math.Max(Displacement(start.B,end.B),Displacement(start.C,end.C)));
        double bound=Up(radius+displacement);
        var hit=CameraSphere.Sweep(eyeStart,eyeEnd,bound,start,out _);
        // The inflated reserve can overlap initially even if the actual
        // moving triangle does not. Never export a time-of-impact fraction.
        return hit switch
        {
            EnvelopeContact.Clear=>DynamicReserveKind.ClearReference,
            EnvelopeContact.InitialContact or EnvelopeContact.Impact=>DynamicReserveKind.PotentialContact,
            _=>DynamicReserveKind.Unknown
        };
    }
}
#endif
