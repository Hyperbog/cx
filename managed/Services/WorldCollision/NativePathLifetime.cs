#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

// Observed installation identity, never proof of all native path writers.
// Invalidate at installer entry, publish only the matching completed call.
internal struct NativePathLifetime
{
    private long _pending;
    internal long Generation { get; private set; }
    // Entry to the installer is mutation evidence even if the observed
    // result is an empty path or a failed readback. Completion cannot
    // erase it. Generation remains the narrower successful-install label.
    internal long Mutation { get; private set; }
    internal void InvalidateObservation(){_pending=0;Generation=0;}
    internal void Retire(){InvalidateObservation();Mutation=0;}
    internal void Begin(long serial)
    {
        InvalidateObservation();
        if(serial>0){Mutation=serial;_pending=serial;}
    }
    internal bool Complete(long serial,bool observed)
    {
        if(serial<=0||_pending!=serial)return false;
        InvalidateObservation();
        if(observed)Generation=serial;
        return observed;
    }
    internal void Advanced(long serial)
    {if(serial>Mutation)Mutation=serial;}
}

// Negative authority only: an observed mutation, scope change, or in-flight
// writer vetoes a legacy edit. Equal stamps do NOT prove all native writers
// were observed. No stamp on either side preserves the historical fallback.
internal readonly record struct NativePathFence(long Watch,long Epoch,long Mutation,bool Busy)
{
    internal static bool KeepWatch(bool active,bool drain,bool same)
        =>active||(drain&&same);
    internal static bool AllowsLegacyWrite(NativePathFence before,NativePathFence after)
        =>before==after&&!before.Busy;
}
internal readonly record struct NativeWireAttempt(long Serial,long Input,uint Actor,uint Area,
    byte Sequence,byte Flags,long Tick)
{
    // No modulo ordering, no inferred delivery or acknowledgment. Zero is
    // a valid wire sequence. Only a recent same-identity byte association.
    internal bool Candidate(uint actor,uint area,int sequence,long now,long lease)=>
        Serial>0&&Input>0&&Actor==actor&&Area==area&&sequence==Sequence&&
        lease>0&&now>=Tick&&unchecked((ulong)now-(ulong)Tick)<(ulong)lease;
}
#endif
