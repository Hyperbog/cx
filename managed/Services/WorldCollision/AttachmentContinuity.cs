#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

internal static class AttachmentContinuity
{
    internal static bool Same(long before,long after)=>
        before>0&&before<long.MaxValue&&before==after;
}
#endif
