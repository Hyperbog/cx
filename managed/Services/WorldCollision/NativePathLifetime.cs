#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

// Observed installation identity, never proof of all native path writers.
// Invalidate at installer entry, publish only the matching completed call.
internal struct NativePathLifetime
{
    private long _pending;
    internal long Generation { get; private set; }
    internal void Retire(){_pending=0;Generation=0;}
    internal void Begin(long serial){Retire();if(serial>0)_pending=serial;}
    internal bool Complete(long serial,bool observed)
    {
        if(serial<=0||_pending!=serial)return false;
        Retire();
        if(observed)Generation=serial;
        return observed;
    }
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
