#if CX_CONTACT_CAPTURE
using System;
using CX.Services.WorldCollision;

namespace CX.Framework;

// Call-local diagnostic only. Scope labels do not attest a native lifetime,
// command delivery, or all-writer coverage. Never expose a retirement receipt.
internal sealed class HostQueueInsertionProbe
{
    private readonly HostQueueScopedCopySource _source;
    private readonly HostQueueInventoryReference _inventory;
    private readonly HostQueueCopyLayout _layout;
    private readonly ulong _payload;
    private readonly long _copyToken;
    private bool _closed;
    private HostQueueInsertionProbe(HostQueueScopedCopySource source,HostQueueCopyLayout layout,
        HostQueueInventoryReference inventory,ulong payload,long token)
    { _source=source;_layout=layout;_inventory=inventory;_payload=payload;_copyToken=token; }

    internal static HostQueueInsertionProbe? Open(RetirementScope scope,HostQueueCopyLayout layout,
        ulong owner,ulong list,ulong payload)
    {
        if(payload==0)return null;
        var source=new HostQueueScopedCopySource(scope,owner,list);
        var status=HostQueueCopyReader.Capture(source,layout,out var h,out var rows);
        var inventory=new HostQueueInventoryReference(source.Key);
        if(status!=HostQueueCopyStatus.Observed||!inventory.Open(h,rows,scope.HostThread))
        {source.Revoke();return null;}
        long token=source.Begin();
        if(token==0){source.Revoke();return null;}
        return new(source,layout,inventory,payload,token);
    }
    internal bool Complete(ulong wrapper)=>Complete(wrapper,out _,out _);
    internal bool Complete(ulong wrapper,out HostLifetimeId payloadId,out HostLifetimeId wrapperId)
    {
        payloadId=wrapperId=default;
        if(_closed)return false;
        _closed=true;
        try
        {
            if(wrapper==0||!_source.Birth(_copyToken,HostQueueCopyKind.Payload,_payload,out var p)||
                !_source.Birth(_copyToken,HostQueueCopyKind.Wrapper,wrapper,out var w)||
                !_source.End(_copyToken))return false;
            var status=HostQueueCopyReader.Capture(_source,_layout,out var h,out var rows);
            if(status!=HostQueueCopyStatus.Observed||h.Count!=1||h.Active!=default||
                rows[0].Wrapper!=w||rows[0].Payload.Id!=p)return false;
            var before=new HostQueueHeader(_source.Key,0,default,default,default);
            long token=_inventory.Begin(before,Array.Empty<HostQueueRow>(),_source.Key.Scope.HostThread,
                new(HostQueueWrite.Tail,rows[0].Payload));
            if(token==0||!_inventory.Finish(token,h,rows,_source.Key.Scope.HostThread,w))return false;
            payloadId=p;wrapperId=w;return true;
        }
        finally{_source.Revoke();} // no generation or pointer survives as a live receipt
    }
    internal void Close(){_closed=true;_source.Revoke();}
}
#endif
