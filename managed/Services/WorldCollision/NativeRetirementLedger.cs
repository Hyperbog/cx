#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;

namespace CX.Services.WorldCollision;

// Declared producer identities, not native pointer identities. A future
// adapter must independently attest every field and the ordered transport.
internal readonly record struct RetirementScope(long Session,long Epoch,long Watch,uint Actor,uint Area,
    int ClientThread,int HostThread)
{
    internal bool Valid=>Session>0&&Epoch>0&&Watch>0&&Actor!=0&&Area!=0&&ClientThread>0&&HostThread>0;
}
internal enum RetirementEdge
{
    Input,Attempt,InputEnd,Stop,NotSent,Receive,Insert,ReceiveEnd,AiBegin,Continuation,AiEnd,
    DispatchRetain,DispatchRetire,CancelRetire,Abort,PathInstall,PathRetire,Emit,Apply,CorrectionEnd,
    HostSeal,ClientSeal,QuietLocal,Revoke,Takeover,Lost
}
// Id/Related are generation identities, never addresses or wire bytes.
// Code: attempt/receive/emit=wire byte; ReceiveEnd=explicit insertion count;
// AiEnd=native result (Related=observed root changed 0/1); Apply=correction pending 0/1.
internal readonly record struct RetirementEvent(RetirementScope Scope,long Ordinal,int Thread,
    RetirementEdge Edge,long Id=0,long Related=0,int Code=0);
internal enum RetirementFault { None, Scope, Order, Sequence, Budget, Revoked, Takeover, Lost }
internal readonly record struct DeclaredActionLineage(long Node,long Parent,long Attempt,long Input,int Wire,bool Retired)
{
    internal bool Valid=>Node>0&&Attempt>0&&Input>0&&Wire is >=0 and <=255;
    internal bool NativeAttested=>false;
}
internal enum RetirementReceiveMatch { None, Candidate, Ambiguous, Invalid }
internal readonly record struct RetirementReceiveCandidate(RetirementReceiveMatch Kind,long Attempt)
{
    internal bool DeliveryAttested=>false;
}
internal readonly record struct RetirementReview(bool DeclaredComplete,RetirementFault Fault,
    int PendingAttempts,int LiveActions,int PendingUpdates,bool PathPending,int RootChangedReturns)
{
    internal bool ResidualAuthority=>false;
    internal bool RouteAuthority=>false;
    internal bool ReplacementEnabled=>false;
    internal LegacyCorrectionGroup Legacy=>LegacyCorrectionGroup.All;
}

// Cold reference, single serialized reader. Bounded by event and record caps;
// no reset, timers, native reads/writes, or runtime producer attached.
internal sealed class NativeRetirementLedger
{
    internal const int MaxEvents=256,MaxAttempts=16,MaxActions=32,MaxUpdates=32;
    private sealed class AttemptEntry(long input,int wire)
    { internal readonly long Input=input; internal readonly int Wire=wire; internal bool Resolved,Inserted; }
    private enum NodeState { Queued,Executing,Returned,Retired }
    private sealed class Node(long attempt,long parent)
    { internal readonly long Attempt=attempt,Parent=parent; internal NodeState State; internal int Result; internal bool Child,Aborted; }
    private sealed class Update
    { internal bool Applied,Pending; }
    private readonly RetirementScope _scope;
    private readonly Dictionary<long,AttemptEntry> _attempts=new();
    private readonly Dictionary<long,Node> _nodes=new();
    private readonly Dictionary<long,Update> _updates=new();
    private long _ordinal,_lastInput,_input,_lastAttempt,_receive,_lastNode,_executing,_returned,
        _stop,_path,_lastPath,_lastUpdate,_finalUpdate;
    private bool _hostSealed,_clientSealed;
    private int _changed;
    private RetirementFault _fault;
    internal NativeRetirementLedger(RetirementScope scope)
    { _scope=scope;if(!scope.Valid)_fault=RetirementFault.Scope; }
    internal RetirementReview Review
    {
        get
        {
            int a=0,n=0,u=0;
            foreach(var v in _attempts.Values)if(!v.Resolved)a++;
            foreach(var v in _nodes.Values)if(v.State!=NodeState.Retired)n++;
            foreach(var v in _updates.Values)if(!v.Applied||v.Pending)u++;
            return new(_clientSealed&&_fault==0,_fault,a,n,u,_path!=0,_changed);
        }
    }
    // A candidate is never a transport identity, even when unique.
    // Include all unresolved attempts; a latest-attempt rule loses older work.
    internal RetirementReceiveCandidate Candidate(RetirementScope scope,int wire)
    {
        if(_fault!=0||scope!=_scope||wire is <0 or >255||_hostSealed)
            return new(RetirementReceiveMatch.Invalid,0);
        long id=0;
        foreach(var p in _attempts)
        {
            if(p.Value.Resolved||p.Value.Wire!=wire)continue;
            if(id!=0)return new(RetirementReceiveMatch.Ambiguous,0);
            id=p.Key;
        }
        return id==0?default:new(RetirementReceiveMatch.Candidate,id);
    }
    internal DeclaredActionLineage Lineage(long id)
    {
        if(!_nodes.TryGetValue(id,out var node)||!_attempts.TryGetValue(node.Attempt,out var attempt))
            return default;
        return new(id,node.Parent,node.Attempt,attempt.Input,attempt.Wire,node.State==NodeState.Retired);
    }
    private bool Fail(RetirementFault f){if(_fault==0)_fault=f;return false;}
    private static bool Client(RetirementEdge e)=>e is RetirementEdge.Input or RetirementEdge.Attempt or
        RetirementEdge.InputEnd or RetirementEdge.Stop or RetirementEdge.NotSent or RetirementEdge.PathInstall or
        RetirementEdge.PathRetire or RetirementEdge.Apply or RetirementEdge.CorrectionEnd or RetirementEdge.ClientSeal or
        RetirementEdge.QuietLocal;
    internal bool Add(in RetirementEvent e)
    {
        if(_fault!=0)return false;
        if(e.Scope!=_scope||e.Thread!=(Client(e.Edge)?_scope.ClientThread:_scope.HostThread))
            return Fail(RetirementFault.Scope);
        if(_ordinal>=MaxEvents)return Fail(RetirementFault.Budget);
        if(e.Ordinal!=_ordinal+1)return Fail(RetirementFault.Order);
        _ordinal=e.Ordinal;
        if(e.Edge==RetirementEdge.Revoke)return Fail(RetirementFault.Revoked);
        if(e.Edge==RetirementEdge.Takeover)return Fail(RetirementFault.Takeover);
        if(e.Edge==RetirementEdge.Lost)return Fail(RetirementFault.Lost);
        if(_clientSealed)return Fail(RetirementFault.Sequence);
        if(_hostSealed&&!Client(e.Edge)&&e.Edge!=RetirementEdge.Emit)return Fail(RetirementFault.Sequence);
        // Reject unexpected payload fields rather than silently ignoring them.
        if(e.Related!=0&&e.Edge is not (RetirementEdge.Attempt or RetirementEdge.Insert or
            RetirementEdge.Continuation or RetirementEdge.AiEnd or RetirementEdge.PathInstall or RetirementEdge.Emit))
            return Fail(RetirementFault.Sequence);
        if(e.Code!=0&&e.Edge is not (RetirementEdge.Attempt or RetirementEdge.Receive or RetirementEdge.ReceiveEnd or
            RetirementEdge.AiEnd or RetirementEdge.Emit or RetirementEdge.Apply))
            return Fail(RetirementFault.Sequence);
        switch(e.Edge)
        {
            case RetirementEdge.Input:
                if(_stop!=0||_input!=0||e.Id<=_lastInput)break;
                _lastInput=_input=e.Id;return true;
            case RetirementEdge.Attempt:
                if(_input==0||e.Related!=_input||e.Id<=_lastAttempt||e.Code is <0 or >255)break;
                if(_attempts.Count>=MaxAttempts)return Fail(RetirementFault.Budget);
                _attempts.Add(e.Id,new(_input,e.Code));_lastAttempt=e.Id;return true;
            case RetirementEdge.InputEnd:
                if(_input==0||e.Id!=_input)break;
                _input=0;return true;
            case RetirementEdge.Stop:
                if(_input!=0||_stop!=0||_lastInput==0||e.Id<=_lastInput)break;
                _stop=e.Id;return true;
            case RetirementEdge.NotSent:
                if(_receive==e.Id||!_attempts.TryGetValue(e.Id,out var unsent)||unsent.Resolved||unsent.Inserted)break;
                unsent.Resolved=true;return true;
            case RetirementEdge.Receive:
                if(_receive!=0||!_attempts.TryGetValue(e.Id,out var received)||received.Resolved||received.Wire!=e.Code)break;
                _receive=e.Id;return true;
            case RetirementEdge.Insert:
                if(_receive==0||e.Related!=_receive||e.Id<=_lastNode||_attempts[_receive].Inserted)break;
                if(_nodes.Count>=MaxActions)return Fail(RetirementFault.Budget);
                _nodes.Add(e.Id,new(_receive,0));_lastNode=e.Id;_attempts[_receive].Inserted=true;return true;
            case RetirementEdge.ReceiveEnd:
                if(_receive==0||e.Id!=_receive||e.Code!=(_attempts[_receive].Inserted?1:0))break;
                _attempts[_receive].Resolved=true;_receive=0;return true;
            case RetirementEdge.AiBegin:
                if(_executing!=0||_returned!=0||!_nodes.TryGetValue(e.Id,out var begin)||begin.State!=NodeState.Queued)break;
                begin.State=NodeState.Executing;begin.Child=false;_executing=e.Id;return true;
            case RetirementEdge.Continuation:
                if(_executing==0||e.Related!=_executing||e.Id<=_lastNode||
                    _nodes[_executing].Child||_nodes[_executing].Aborted)break;
                if(_nodes.Count>=MaxActions)return Fail(RetirementFault.Budget);
                _nodes[_executing].Child=true;_nodes.Add(e.Id,new(_nodes[_executing].Attempt,_executing));_lastNode=e.Id;return true;
            case RetirementEdge.AiEnd:
                if(_executing==0||e.Id!=_executing||e.Code is <1 or >3||e.Related is <0 or >1)break;
                var end=_nodes[e.Id];if(end.Child&&e.Code!=2)break;
                end.State=NodeState.Returned;end.Result=e.Code;_returned=e.Id;_executing=0;
                if(e.Related==1)_changed++;return true;
            case RetirementEdge.DispatchRetain:
            case RetirementEdge.DispatchRetire:
                if(_returned==0||e.Id!=_returned)break;
                var node=_nodes[e.Id];bool retain=e.Edge==RetirementEdge.DispatchRetain;
                if(retain!=(node.Result==1))break;
                node.State=retain?NodeState.Queued:NodeState.Retired;_returned=0;return true;
            case RetirementEdge.CancelRetire:
                if(!_nodes.TryGetValue(e.Id,out var cancel)||cancel.State!=NodeState.Queued)break;
                cancel.State=NodeState.Retired;return true;
            case RetirementEdge.Abort:
                if(_stop==0)break;
                if(e.Id==0)return true; // explicitly no matching action, no retirement
                if(!_nodes.TryGetValue(e.Id,out var abort)||abort.State==NodeState.Retired||abort.Aborted)break;
                abort.Aborted=true;return true;
            case RetirementEdge.PathInstall:
                if(_path!=0||e.Id<=_lastPath||!_attempts.ContainsKey(e.Related))break;
                _path=_lastPath=e.Id;return true;
            case RetirementEdge.PathRetire:
                if(_path==0||e.Id!=_path)break;
                _path=0;return true;
            case RetirementEdge.HostSeal:
                var host=Review;
                if(_stop==0||e.Id!=_stop||_receive!=0||host.PendingAttempts!=0||host.LiveActions!=0)break;
                _hostSealed=true;return true;
            case RetirementEdge.Emit:
                if(e.Id<=_lastUpdate||e.Code is <0 or >255||_finalUpdate!=0||
                    (_hostSealed?e.Related!=_stop:!_attempts.ContainsKey(e.Related)))break;
                if(_updates.Count>=MaxUpdates)return Fail(RetirementFault.Budget);
                _updates.Add(e.Id,new());_lastUpdate=e.Id;if(_hostSealed)_finalUpdate=e.Id;return true;
            case RetirementEdge.Apply:
                if(!_updates.TryGetValue(e.Id,out var apply)||apply.Applied||e.Code is <0 or >1)break;
                // Earlier emissions must be consumed first; no sequence-byte shortcut.
                foreach(var pair in _updates)if(pair.Key<e.Id&&!pair.Value.Applied)return Fail(RetirementFault.Sequence);
                apply.Applied=true;apply.Pending=e.Code==1;return true;
            case RetirementEdge.CorrectionEnd:
                if(!_updates.TryGetValue(e.Id,out var correction)||!correction.Applied||!correction.Pending)break;
                correction.Pending=false;return true;
            case RetirementEdge.QuietLocal:
                if(e.Id!=0)break;
                return true;
            case RetirementEdge.ClientSeal:
                var client=Review;
                if(!_hostSealed||_finalUpdate==0||e.Id!=_stop||client.PathPending||client.PendingUpdates!=0)break;
                _clientSealed=true;return true;
        }
        return Fail(RetirementFault.Sequence);
    }
}
#endif
