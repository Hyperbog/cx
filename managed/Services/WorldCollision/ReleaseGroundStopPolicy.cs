#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

// The evidence belongs to one currently executing native drive action.
// Zero remaining continuations is not a retirement or abort receipt.
internal readonly record struct ReleaseGroundStopEvidence(bool FilteredStop,long Request,long CurrentRequest,
    long Tick,long Now,long Epoch,long CurrentEpoch,int Remaining,int Rebuild,int Sequence,int PathSequence,
    int Components,bool PathStable,bool RootStable);
internal static class ReleaseGroundStopPolicy
{
    internal static bool Refuse(in ReleaseGroundStopEvidence e)=>e.FilteredStop&&
        e.Request>0&&e.Request==e.CurrentRequest&&e.Epoch>0&&e.Epoch==e.CurrentEpoch&&
        e.Now>=e.Tick&&unchecked((ulong)e.Now-(ulong)e.Tick)<250&&
        e.Remaining==0&&e.Rebuild==0&&e.Sequence>=0&&e.Sequence<=255&&
        e.Sequence==e.PathSequence&&e.Components==2&&e.PathStable&&e.RootStable;
}
#endif
