#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;

namespace CX.Services.WorldCollision;

// Slot is an opaque declared identity label (not a dereferenceable address).
// Generation distinguishes successive lifetimes even at a reused slot.
internal readonly record struct HostLifetimeId(long Generation,long Slot)
{
    internal bool Valid=>Generation>0&&Slot>0;
}
internal enum HostActionEdge
{
    OpenEmpty, InsertTail, PopHead, Activate, AiReturn, ActiveClear, ReinsertHead,
    CancelDecision, CancelDetach, ParametersCleaned, PayloadDestroyed, AbortHead, Revoke, Lost
}
internal readonly record struct HostActionEvent(RetirementScope Scope,long Ordinal,int Thread,
    HostActionEdge Edge,HostLifetimeId Action=default,HostLifetimeId Wrapper=default,long Parent=0,int Result=0);
internal enum HostActionPhase { Queued, Detached, Active, Returned, Inactive, CancelDetached, Cleaned, Destroyed }
internal readonly record struct HostActionHistory(HostLifetimeId Action,HostLifetimeId Wrapper,
    long Parent,HostActionPhase Phase,int Result,int Aborts)
{
    internal bool Valid=>Action.Valid;
    internal bool NativeAttested=>false;
}
internal readonly record struct HostActionReview(bool DeclaredEmpty,RetirementFault Fault,
    int Queued,int Outstanding,long Dispatch,long Cancel)
{
    internal bool NativeAuthority=>false;
    internal bool ReplacementEnabled=>false;
    internal LegacyCorrectionGroup Legacy=>LegacyCorrectionGroup.All;
}

// One declared host queue, initially empty, drive actions only, one serialized
// producer. Unsupported preexisting work or concurrent writers must refuse.
// No runtime adapter: even PayloadDestroyed is an input declaration.
internal sealed class HostActionLifetimeReference
{
    internal const int MaxEvents=256,MaxActions=32;
    private readonly RetirementScope _scope;
    private readonly Dictionary<long,HostActionHistory> _nodes=new();
    private readonly List<long> _queue=new();
    private long _ordinal,_lastAction,_lastWrapper,_dispatch,_cancel;
    private bool _open;
    private RetirementFault _fault;
    internal HostActionLifetimeReference(RetirementScope scope)
    { _scope=scope;if(!scope.Valid)_fault=RetirementFault.Scope; }
    internal HostActionHistory History(long id)=>_nodes.TryGetValue(id,out var n)?n:default;
    internal HostActionReview Review
    {
        get
        {
            int count=0;
            foreach(var n in _nodes.Values)if(n.Phase!=HostActionPhase.Destroyed)count++;
            return new(_open&&_fault==0&&count==0&&_queue.Count==0&&_dispatch==0&&_cancel==0,
                _fault,_queue.Count,count,_dispatch,_cancel);
        }
    }
    private bool Fail(RetirementFault f){if(_fault==0)_fault=f;return false;}
    private bool FreshWrapper(HostLifetimeId w)
    {
        if(!w.Valid||w.Generation<=_lastWrapper)return false;
        foreach(var n in _nodes.Values)if(n.Wrapper.Valid&&n.Wrapper.Slot==w.Slot)return false;
        return true;
    }
    private bool FreshAction(HostLifetimeId a)
    {
        if(!a.Valid||a.Generation<=_lastAction)return false;
        foreach(var n in _nodes.Values)if(n.Phase!=HostActionPhase.Destroyed&&n.Action.Slot==a.Slot)return false;
        return true;
    }
    internal bool Add(in HostActionEvent e)
    {
        if(_fault!=0)return false;
        if(e.Scope!=_scope||e.Thread!=_scope.HostThread)return Fail(RetirementFault.Scope);
        if(_ordinal>=MaxEvents)return Fail(RetirementFault.Budget);
        if(e.Ordinal!=_ordinal+1)return Fail(RetirementFault.Order);
        _ordinal=e.Ordinal;
        if(e.Edge==HostActionEdge.Revoke)return Fail(RetirementFault.Revoked);
        if(e.Edge==HostActionEdge.Lost)return Fail(RetirementFault.Lost);
        if(e.Parent!=0&&e.Edge!=HostActionEdge.InsertTail||
            e.Result!=0&&e.Edge is not (HostActionEdge.AiReturn or HostActionEdge.CancelDecision))
            return Fail(RetirementFault.Sequence);
        if(!_open)
        {
            if(e.Edge!=HostActionEdge.OpenEmpty||e.Action!=default||e.Wrapper!=default)
                return Fail(RetirementFault.Sequence);
            _open=true;return true;
        }
        if(_cancel!=0&&e.Edge!=HostActionEdge.CancelDetach)return Fail(RetirementFault.Sequence);
        var n=History(e.Action.Generation);
        bool same=n.Valid&&n.Action==e.Action;
        bool head=_queue.Count>0&&_queue[0]==e.Action.Generation;
        bool wrapper=same&&n.Wrapper.Valid&&n.Wrapper==e.Wrapper;
        if(e.Wrapper!=default&&e.Edge is not (HostActionEdge.InsertTail or HostActionEdge.PopHead or
            HostActionEdge.ReinsertHead or HostActionEdge.CancelDecision or HostActionEdge.CancelDetach or HostActionEdge.AbortHead))
            return Fail(RetirementFault.Sequence);
        switch(e.Edge)
        {
            case HostActionEdge.InsertTail:
                if(!FreshAction(e.Action)||!FreshWrapper(e.Wrapper))break;
                if(_dispatch!=0)
                {
                    if(e.Parent!=_dispatch||History(_dispatch).Phase!=HostActionPhase.Active)break;
                    foreach(var child in _nodes.Values)if(child.Parent==e.Parent) return Fail(RetirementFault.Sequence);
                }
                else if(e.Parent!=0)break;
                if(_nodes.Count>=MaxActions)return Fail(RetirementFault.Budget);
                _lastAction=e.Action.Generation;_lastWrapper=e.Wrapper.Generation;
                _nodes.Add(_lastAction,new(e.Action,e.Wrapper,e.Parent,HostActionPhase.Queued,0,0));
                _queue.Add(_lastAction);return true;
            case HostActionEdge.PopHead:
                if(_dispatch!=0||!head||!wrapper||n.Phase!=HostActionPhase.Queued)break;
                _queue.RemoveAt(0);_dispatch=e.Action.Generation;
                _nodes[_dispatch]=n with { Wrapper=default,Phase=HostActionPhase.Detached,Result=0 };return true;
            case HostActionEdge.Activate:
                if(!same||_dispatch!=e.Action.Generation||n.Phase!=HostActionPhase.Detached)break;
                _nodes[_dispatch]=n with { Phase=HostActionPhase.Active };return true;
            case HostActionEdge.AiReturn:
                if(!same||_dispatch!=e.Action.Generation||n.Phase!=HostActionPhase.Active||e.Result is <1 or >3)break;
                foreach(var child in _nodes.Values)if(child.Parent==_dispatch&&e.Result!=2)return Fail(RetirementFault.Sequence);
                _nodes[_dispatch]=n with { Phase=HostActionPhase.Returned,Result=e.Result };return true;
            case HostActionEdge.ActiveClear:
                if(!same||_dispatch!=e.Action.Generation||n.Phase!=HostActionPhase.Returned)break;
                _nodes[_dispatch]=n with { Phase=HostActionPhase.Inactive };return true;
            case HostActionEdge.ReinsertHead:
                if(!same||_dispatch!=e.Action.Generation||n.Phase!=HostActionPhase.Inactive||n.Result!=1||!FreshWrapper(e.Wrapper))break;
                _lastWrapper=e.Wrapper.Generation;_queue.Insert(0,_dispatch);
                _nodes[_dispatch]=n with { Wrapper=e.Wrapper,Phase=HostActionPhase.Queued };_dispatch=0;return true;
            case HostActionEdge.CancelDecision:
                if(_dispatch!=0||!wrapper||n.Phase!=HostActionPhase.Queued||e.Result is <0 or >1)break;
                if(e.Result==1)_cancel=e.Action.Generation;return true;
            case HostActionEdge.CancelDetach:
                if(!wrapper||_cancel!=e.Action.Generation||n.Phase!=HostActionPhase.Queued)break;
                if(!_queue.Remove(_cancel))break;
                _nodes[_cancel]=n with { Wrapper=default,Phase=HostActionPhase.CancelDetached };_cancel=0;return true;
            case HostActionEdge.ParametersCleaned:
                if(!same||!((n.Phase==HostActionPhase.Inactive&&_dispatch==e.Action.Generation&&n.Result is 2 or 3)||
                    n.Phase==HostActionPhase.CancelDetached))break;
                _nodes[e.Action.Generation]=n with { Phase=HostActionPhase.Cleaned };return true;
            case HostActionEdge.PayloadDestroyed:
                if(!same||n.Phase!=HostActionPhase.Cleaned)break;
                _nodes[e.Action.Generation]=n with { Phase=HostActionPhase.Destroyed };
                if(_dispatch==e.Action.Generation)_dispatch=0;return true;
            case HostActionEdge.AbortHead:
                // Native abort inspects the queued head, NOT the executing payload.
                // No match is meaningful only for this declared all-drive queue.
                if(_queue.Count==0&&e.Action==default&&e.Wrapper==default)return true;
                if(!head||!wrapper||n.Phase!=HostActionPhase.Queued)break;
                _nodes[e.Action.Generation]=n with { Aborts=n.Aborts+1 };return true;
        }
        return Fail(RetirementFault.Sequence);
    }
}
#endif
