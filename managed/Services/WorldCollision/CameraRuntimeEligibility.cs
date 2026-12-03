#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

[Flags]
internal enum CameraRuntimeBlocker
{
    None=0, NativeUnattested=1, Incomplete=2, Refused=4, NotClear=8,
    Expired=16, TimeBudget=32, AllocationBudget=64, InvalidMeasurement=128,
    WorkBudget=256
}

// Diagnostic eligibility assessment only. No configurable path to a native
// permit: this reference implementation cannot attest native coverage.
internal static class CameraRuntimeEligibility
{
    internal static CameraRuntimeBlocker Assess(CameraReferenceKind kind,GeometryGap gaps,
        bool sameObservation,double milliseconds,long bytes,double timeLimit,long byteLimit)
    {
        var result=CameraRuntimeBlocker.NativeUnattested;
        if (gaps!=GeometryGap.None) result|=CameraRuntimeBlocker.Incomplete;
        if ((gaps&GeometryGap.Budget)!=0) result|=CameraRuntimeBlocker.WorkBudget;
        if (kind==CameraReferenceKind.Refused) result|=CameraRuntimeBlocker.Refused;
        if (kind!=CameraReferenceKind.ClearReference) result|=CameraRuntimeBlocker.NotClear;
        if (!sameObservation) result|=CameraRuntimeBlocker.Expired;
        if (!double.IsFinite(milliseconds) || milliseconds<0 || bytes<0 ||
            !double.IsFinite(timeLimit) || timeLimit<=0 || byteLimit<0)
            return result|CameraRuntimeBlocker.InvalidMeasurement;
        if (milliseconds>timeLimit) result|=CameraRuntimeBlocker.TimeBudget;
        if (bytes>byteLimit) result|=CameraRuntimeBlocker.AllocationBudget;
        return result;
    }
}
#endif
