namespace CX.Framework;

public static unsafe partial class EngineLayout
{
    // Isolated Windows host copy-only fields, EFP-6E.3D.4.
    // Untyped rows deliberately do not generate direct-dereference views.
    public static readonly int HostQueueOwnerList = Field("HostQueueOwner", "list");
    public static readonly int HostQueueOwnerActive = Field("HostQueueOwner", "active");
    public static readonly int HostQueueListHead = Field("HostQueueList", "head");
    public static readonly int HostQueueListTail = Field("HostQueueList", "tail");
    public static readonly int HostQueueListCount = Field("HostQueueList", "count");
    public static readonly int HostQueueNodePrev = Field("HostQueueNode", "prev");
    public static readonly int HostQueueNodeNext = Field("HostQueueNode", "next");
    public static readonly int HostQueueNodePayload = Field("HostQueueNode", "payload");
    public static readonly int HostQueuePayloadType = Field("HostQueueAction", "type");
#if CX_CONTACT_CAPTURE
    internal static bool TryHostQueueCopyLayout(ExtenderLog log,out HostQueueCopyLayout layout)
    {
        layout=default;
        if(!System.OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17"||
            !Require(log,"HostQueueCopy","HostQueueOwner","HostQueueList","HostQueueNode","HostQueueAction"))return false;
        layout=new(HostQueueOwnerList,HostQueueOwnerActive,HostQueueListHead,HostQueueListTail,HostQueueListCount,
            HostQueueNodePrev,HostQueueNodeNext,HostQueueNodePayload,HostQueuePayloadType);
        return layout.Valid;
    }
#endif
}
