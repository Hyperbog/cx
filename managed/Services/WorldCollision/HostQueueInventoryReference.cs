#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;

namespace CX.Services.WorldCollision;

internal readonly record struct HostQueueKey(RetirementScope Scope,HostLifetimeId Owner,HostLifetimeId List)
{
    internal bool Valid=>Scope.Valid&&Owner.Valid&&List.Valid;
}
internal readonly record struct HostQueuePayload(HostLifetimeId Id,uint Type)
{
    internal bool Drive=>Id.Valid&&Type==0x33;
}
internal readonly record struct HostQueueRow(HostLifetimeId Wrapper,HostQueuePayload Payload,
    HostLifetimeId Prev,HostLifetimeId Next);
internal readonly record struct HostQueueHeader(HostQueueKey Key,int Count,HostLifetimeId Head,
    HostLifetimeId Tail,HostQueuePayload Active);
internal enum HostQueueWrite { Tail, FreshHead, Before, Remove, Activate, ClearActive, ReinsertHead }
internal readonly record struct HostQueueMutation(HostQueueWrite Kind,HostQueuePayload Payload,
    HostLifetimeId Anchor=default);
internal readonly record struct HostQueueInventoryReview(bool Observed,RetirementFault Fault,long Mutation,
    bool Busy,int Queued,bool Active,int TrackedPayloads)
{
    internal bool NativeAuthority=>false;
    internal bool RetirementAttested=>false;
    internal bool ReplacementEnabled=>false;
    internal LegacyCorrectionGroup Legacy=>LegacyCorrectionGroup.All;
}

// Cold declared inventory reader, not a native collector. A detached payload
// stays tracked forever in this foundation: absence never proves destruction.
internal sealed class HostQueueInventoryReference
{
    internal const int MaxRows=32,MaxPayloads=32,MaxMutations=128;
    private readonly HostQueueKey _key;
    private readonly Dictionary<long,HostQueuePayload> _payloads=new();
    private HostQueueHeader _header;
    private HostQueueRow[] _rows=Array.Empty<HostQueueRow>();
    private HostQueueMutation _pending;
    private long _serial,_lastPayload,_lastWrapper;
    private bool _open,_busy;
    private RetirementFault _fault;
    internal HostQueueInventoryReference(HostQueueKey key)
    { _key=key;if(!key.Valid)_fault=RetirementFault.Scope; }
    internal HostQueueInventoryReview Review=>new(_open&&_fault==0&&!_busy,_fault,_serial,_busy,
        _rows.Length,_header.Active.Id.Valid,_payloads.Count);
    private bool Fail(RetirementFault f){if(_fault==0)_fault=f;return false;}
    internal void Lose()=>Fail(RetirementFault.Lost);
    internal void Revoke()=>Fail(RetirementFault.Revoked);
    private bool Scope(HostQueueHeader h,int thread)
        =>h.Key==_key&&thread==_key.Scope.HostThread;
    private bool Validate(HostQueueHeader h,ReadOnlySpan<HostQueueRow> rows,int thread)
    {
        if(!Scope(h,thread))return Fail(RetirementFault.Scope);
        if(rows.Length>MaxRows||h.Count>MaxRows)return Fail(RetirementFault.Budget);
        if(h.Count!=rows.Length||h.Head!=(rows.IsEmpty?default:rows[0].Wrapper)||
            h.Tail!=(rows.IsEmpty?default:rows[^1].Wrapper))return Fail(RetirementFault.Sequence);
        if(h.Active!=default&&!h.Active.Drive)return Fail(RetirementFault.Sequence);
        for(int i=0;i<rows.Length;i++)
        {
            var r=rows[i];
            if(!r.Wrapper.Valid||!r.Payload.Drive||
                r.Prev!=(i==0?default:rows[i-1].Wrapper)||r.Next!=(i+1==rows.Length?default:rows[i+1].Wrapper)||
                (h.Active.Id.Valid&&(r.Payload.Id.Slot==h.Active.Id.Slot||
                r.Payload.Id.Generation==h.Active.Id.Generation||r.Wrapper.Slot==h.Active.Id.Slot)))
                return Fail(RetirementFault.Sequence);
            for(int j=0;j<rows.Length;j++)
            {
                var s=rows[j];
                if(r.Wrapper.Slot==s.Payload.Id.Slot||
                    (j!=i&&(r.Wrapper.Slot==s.Wrapper.Slot||r.Wrapper.Generation==s.Wrapper.Generation||
                    r.Payload.Id.Slot==s.Payload.Id.Slot||r.Payload.Id.Generation==s.Payload.Id.Generation)))
                    return Fail(RetirementFault.Sequence);
            }
        }
        return true;
    }
    internal bool Open(HostQueueHeader h,ReadOnlySpan<HostQueueRow> rows,int thread)
    {
        if(_fault!=0)return false;
        if(_open||!Validate(h,rows,thread)||!rows.IsEmpty||h.Active!=default)
            return Fail(RetirementFault.Sequence);
        _header=h;_open=true;return true;
    }
    internal bool Observe(HostQueueHeader h,ReadOnlySpan<HostQueueRow> rows,int thread)
    {
        if(_fault!=0)return false;
        if(!_open||_busy||!Validate(h,rows,thread)||h!=_header||!rows.SequenceEqual(_rows))
            return Fail(RetirementFault.Sequence);
        return true;
    }
    // Entry invalidates the stable sample even if native completion is lost.
    // Caller must invoke Lose for an unsupported writer, not ignore it.
    internal long Begin(HostQueueHeader before,ReadOnlySpan<HostQueueRow> rows,int thread,HostQueueMutation write)
    {
        if(_fault!=0)return 0;
        if(_serial>=MaxMutations){Fail(RetirementFault.Budget);return 0;}
        if(!Observe(before,rows,thread))return 0;
        _serial++;_busy=true;_pending=write;
        if(!Enum.IsDefined(write.Kind)||!write.Payload.Drive||
            ((write.Kind is HostQueueWrite.Before or HostQueueWrite.Remove)?!write.Anchor.Valid:write.Anchor!=default))
        {Fail(RetirementFault.Sequence);return 0;}
        return _serial;
    }
    private bool Known(HostQueuePayload p)=>_payloads.TryGetValue(p.Id.Generation,out var known)&&known==p;
    private bool Detached(HostQueuePayload p)=>Known(p)&&_header.Active!=p&&
        Array.FindIndex(_rows,r=>r.Payload==p)<0;
    private bool FreshPayload(HostQueuePayload p)
    {
        if(p.Id.Generation<=_lastPayload)return false;
        foreach(var v in _payloads.Values)if(v.Id.Slot==p.Id.Slot)return false;
        foreach(var r in _rows)if(r.Wrapper.Slot==p.Id.Slot)return false;
        return true;
    }
    private bool FreshWrapper(HostLifetimeId w,HostQueuePayload p)
    {
        if(!w.Valid||w.Generation<=_lastWrapper||w.Slot==p.Id.Slot)return false;
        foreach(var v in _payloads.Values)if(v.Id.Slot==w.Slot)return false;
        foreach(var r in _rows)if(r.Wrapper.Slot==w.Slot)return false;
        return true;
    }
    // receipt = declared returned wrapper on insert, returned payload ID on
    // remove, default for active-field changes. No actual ABI invocation.
    internal bool Finish(long token,HostQueueHeader after,ReadOnlySpan<HostQueueRow> rows,int thread,HostLifetimeId receipt=default)
    {
        if(_fault!=0)return false;
        if(!_busy||token!=_serial||!Validate(after,rows,thread))return Fail(RetirementFault.Sequence);
        var p=_pending.Payload;var active=_header.Active;
        var expected=new List<HostQueueRow>(_rows);
        int i=Array.FindIndex(_rows,r=>r.Wrapper==_pending.Anchor);
        bool fresh=false,insert=false;
        switch(_pending.Kind)
        {
            case HostQueueWrite.Tail:
            case HostQueueWrite.FreshHead:
            case HostQueueWrite.Before:
            case HostQueueWrite.ReinsertHead:
                fresh=_pending.Kind!=HostQueueWrite.ReinsertHead;insert=true;
                if(active!=default&& !fresh||!FreshWrapper(receipt,p)||
                    (fresh?!FreshPayload(p):!Detached(p)))return Fail(RetirementFault.Sequence);
                if(fresh&&_payloads.Count>=MaxPayloads)return Fail(RetirementFault.Budget);
                if(_pending.Kind==HostQueueWrite.Before&&i<0)return Fail(RetirementFault.Sequence);
                int at=_pending.Kind==HostQueueWrite.Tail?expected.Count:_pending.Kind==HostQueueWrite.Before?i:0;
                expected.Insert(at,new(receipt,p,default,default));break;
            case HostQueueWrite.Remove:
                if(i<0||expected[i].Payload!=p||receipt!=p.Id)return Fail(RetirementFault.Sequence);
                expected.RemoveAt(i);break;
            case HostQueueWrite.Activate:
                if(active!=default||receipt!=default||!Detached(p))return Fail(RetirementFault.Sequence);
                active=p;break;
            case HostQueueWrite.ClearActive:
                if(active!=p||receipt!=default)return Fail(RetirementFault.Sequence);
                active=default;break;
            default:return Fail(RetirementFault.Sequence);
        }
        if(after.Active!=active||expected.Count!=rows.Length)return Fail(RetirementFault.Sequence);
        for(int j=0;j<rows.Length;j++)
            if(expected[j].Wrapper!=rows[j].Wrapper||expected[j].Payload!=rows[j].Payload)
                return Fail(RetirementFault.Sequence);
        if(fresh){_payloads.Add(p.Id.Generation,p);_lastPayload=p.Id.Generation;}
        if(insert)_lastWrapper=receipt.Generation;
        _rows=rows.ToArray();_header=after;_busy=false;_pending=default;return true;
    }
}
#endif
