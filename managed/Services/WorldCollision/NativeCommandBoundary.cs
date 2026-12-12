#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Effective key mask after existing CX preparation; native state is
// observed, not owned. These labels never authorize a movement edit.
internal readonly record struct NativeCommandStamp(CoordinatedKey Key,long Input,nint App,int Thread,
    CoordinatedIntent Intent,int Mask,NativePathFence Fence,WalkBoundary Walk)
{
    internal bool Identity=>Key.Valid&&Input>0&&App!=0&&Thread>0;
    internal bool SameScope(NativeCommandStamp b)=>Identity&&b.Identity&&Key==b.Key&&
        Input==b.Input&&App==b.App&&Thread==b.Thread;
    internal bool ValidInput=>Enum.IsDefined(Intent)&&Mask>=0&&(Mask&~127)==0&&
        ((Mask&103)!=0)==(Intent==CoordinatedIntent.Active);
    internal bool KnownPath=>Fence.Watch>0&&Fence.Epoch==Key.ControllerEpoch&&!Fence.Busy&&
        Walk.Count>=0&&Walk.Correction>=0&&FiniteWallFace.Finite(Walk.Actual)&&
        FiniteWallFace.Finite(Walk.Desired);
}
internal enum NativeCommandAttemptKind { Unscoped,ScopeChanged,InputChanged,PathUnknown,
    NativeTakeover,PathChanged,UnexpectedWhileStopped,MatchedActive }
internal enum NativeCommandEndKind { Unknown,NoObservedAttempt,SingleMatchedAttempt,UnresolvedAttempts }
internal readonly record struct NativeCommandResult(NativeCommandEndKind Kind,int Attempts,
    int Matched,NativeCommandAttemptKind Last,bool SendStampChanged,bool PathChanged);

// Single synchronous thread-local call. Nested Begin revokes the older
// association; no outer evidence is resurrected. No sequence-byte ordering,
// delivery receipt, cancellation, or route authorization is inferred.
internal struct NativeCommandBoundary
{
    private NativeCommandStamp _start;
    private long _sendBefore;
    private int _attempts,_matched;
    private NativeCommandAttemptKind _last;
    internal long Token=>_start.Input;
    internal long Begin(NativeCommandStamp start,long sendBefore)
    {
        this=default;
        if(!start.Identity||!start.ValidInput)return 0;
        _start=start;_sendBefore=sendBefore;return start.Input;
    }
    internal NativeCommandAttemptKind Attempt(NativeCommandStamp now)
    {
        if(Token<=0)return NativeCommandAttemptKind.Unscoped;
        if(_attempts<int.MaxValue)_attempts++;
        _last=!_start.SameScope(now)?NativeCommandAttemptKind.ScopeChanged:
            !_start.ValidInput||!now.ValidInput||_start.Intent!=now.Intent||_start.Mask!=now.Mask?
                NativeCommandAttemptKind.InputChanged:
            _start.Intent!=CoordinatedIntent.Active?NativeCommandAttemptKind.UnexpectedWhileStopped:
            !_start.KnownPath||!now.KnownPath?NativeCommandAttemptKind.PathUnknown:
            _start.Walk.Server!=0||now.Walk.Server!=0||_start.Walk.Correction!=0||now.Walk.Correction!=0?
                NativeCommandAttemptKind.NativeTakeover:
            _start.Fence!=now.Fence||_start.Walk!=now.Walk?NativeCommandAttemptKind.PathChanged:
            NativeCommandAttemptKind.MatchedActive;
        if(_last==NativeCommandAttemptKind.MatchedActive&&_matched<int.MaxValue)_matched++;
        return _last;
    }
    internal NativeCommandResult Finish(long token,NativeCommandStamp end,long sendAfter)
    {
        if(token<=0||token!=Token)return default;
        var result=new NativeCommandResult(!_start.SameScope(end)?NativeCommandEndKind.Unknown:
            _attempts==0?NativeCommandEndKind.NoObservedAttempt:
            _attempts==1&&_matched==1?NativeCommandEndKind.SingleMatchedAttempt:NativeCommandEndKind.UnresolvedAttempts,
            _attempts,_matched,_last,sendAfter!=_sendBefore,_start.Fence!=end.Fence||_start.Walk!=end.Walk);
        this=default;return result;
    }
    internal void Cancel(long token){if(token>0&&token==Token)this=default;}
}
#endif
