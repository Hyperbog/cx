#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

[Flags]
internal enum NativeGroundBlocker
{
    None=0, Identity=1, NotKeyboard=2, Remote=4, ServerPath=8,
    Correction=16, Airborne=32, NotDriving=64, InvalidPosition=128,
    PathUnattested=256, Released=512, NativeUnattested=1024
}

internal readonly record struct NativeGroundObservation(ulong Session,uint Actor,uint Area,
    ulong Command,Vector3 Actual,Vector3 Desired,bool LocalKeyboard,bool EmbeddedHost,
    bool Driving,bool ServerPath,bool Correction,bool Airborne,bool Released);

// These are observations of a transition, not receipts for a certified route.
// No position comparison establishes what happened between the endpoints.
internal enum NativeGroundTransition { Unknown, OwnershipChanged, NoRootProgress, RootChanged }

internal static class NativeGroundContract
{
    internal static NativeGroundBlocker Screen(in NativeGroundObservation o)
    {
        // No input can remove NativeUnattested in this reference phase.
        NativeGroundBlocker b=NativeGroundBlocker.NativeUnattested;
        if (o.Session==0 || o.Actor==0 || o.Area==0) b|=NativeGroundBlocker.Identity;
        if (!o.LocalKeyboard) b|=NativeGroundBlocker.NotKeyboard;
        if (!o.EmbeddedHost) b|=NativeGroundBlocker.Remote;
        if (o.ServerPath) b|=NativeGroundBlocker.ServerPath;
        if (o.Correction) b|=NativeGroundBlocker.Correction;
        if (o.Airborne) b|=NativeGroundBlocker.Airborne;
        if (!o.Driving) b|=NativeGroundBlocker.NotDriving;
        if (o.Released) b|=NativeGroundBlocker.Released;
        if (o.Command==0) b|=NativeGroundBlocker.PathUnattested;
        if (!FiniteWallFace.Finite(o.Actual) || !FiniteWallFace.Finite(o.Desired))
            b|=NativeGroundBlocker.InvalidPosition;
        return b;
    }

    internal static NativeGroundTransition Observe(in NativeGroundObservation before,
        in NativeGroundObservation after)
    {
        const NativeGroundBlocker invalid=NativeGroundBlocker.Identity|
            NativeGroundBlocker.InvalidPosition|NativeGroundBlocker.PathUnattested;
        if (((Screen(before)|Screen(after))&invalid)!=0) return NativeGroundTransition.Unknown;
        if (before.Session!=after.Session || before.Actor!=after.Actor ||
            before.Area!=after.Area || before.Command!=after.Command)
            return NativeGroundTransition.OwnershipChanged;
        // NativeUnattested is unconditional, so strip it only for descriptive
        // classification. No classification is a permit or animation command.
        if (Screen(before)!=NativeGroundBlocker.NativeUnattested ||
            Screen(after)!=NativeGroundBlocker.NativeUnattested)
            return NativeGroundTransition.OwnershipChanged;
        return before.Actual==after.Actual?NativeGroundTransition.NoRootProgress:
            NativeGroundTransition.RootChanged;
    }
}
#endif
