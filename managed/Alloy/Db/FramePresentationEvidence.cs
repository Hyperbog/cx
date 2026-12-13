#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Alloy.Db;

// Backend-local frame/image association, not a GPU timeline value.
internal readonly record struct BackendPresentationStamp(long Device,long Frame,long Screen)
{
    internal bool Valid=>Device>0&&Frame>=0&&Screen>0;
}
internal readonly record struct EffectiveViewReceipt(long Epoch,long Frame,int Index,uint Scene,uint Camera,
    Vector3 Eye,Matrix4x4 SourceView,Matrix4x4 SourceProjection,Matrix4x4 EffectiveView,
    Matrix4x4 EffectiveProjection,BackendPresentationStamp Screen,long GraphicsSignal=0)
{
    internal bool Valid=>Epoch>0&&Frame>=0&&Scene!=0&&Camera!=0;
}
internal enum FramePresentOutcome { Unknown,Pending,NotQueued,QueueAccepted,SwapchainChanged,QueueFailed,Scope,Unsupported }
internal readonly record struct FramePresentationReceipt(long Epoch,long Frame,BackendPresentationStamp Screen,
    FramePresentOutcome Outcome)
{
    internal bool QueueAcceptanceObserved=>Epoch>0&&Screen.Valid&&Outcome==FramePresentOutcome.QueueAccepted;
    internal bool DisplayCompleted=>false;
    internal bool RendererAuthority=>false;
    internal bool EnforcementEnabled=>false;
}

// One retired frame only; caller serializes via RenderSnapshot's gate.
// Queue-present success is not scan-out or GPU completion.
internal struct FramePresentationTracker
{
    internal FramePresentationReceipt Receipt { get; private set; }
    private int _thread;
    internal void Arm(in FramePublicationReceipt frame,BackendPresentationStamp screen)
    {
        _thread=Environment.CurrentManagedThreadId;
        Receipt=frame.WorldListAcceptanceObserved&&screen.Valid
            ? new(frame.Epoch,frame.Frame,screen,FramePresentOutcome.Pending):default;
    }
    internal void Observe(BackendPresentationStamp screen,FramePresentOutcome outcome,bool boundary)
    {
        if(Receipt.Outcome!=FramePresentOutcome.Pending)return;
        var reason=!boundary?FramePresentOutcome.Unsupported:
            _thread!=Environment.CurrentManagedThreadId||screen!=Receipt.Screen||!screen.Valid
                ?FramePresentOutcome.Scope:outcome;
        if(reason is FramePresentOutcome.Pending or FramePresentOutcome.Unknown)
            reason=FramePresentOutcome.NotQueued;
        Receipt=Receipt with { Outcome=reason };
    }
}
#endif
