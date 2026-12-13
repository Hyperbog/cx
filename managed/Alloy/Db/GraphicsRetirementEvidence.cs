#if CX_CONTACT_CAPTURE
using System;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

// Marks are observational, not a complete writer census. Normalize only
// the frame field: FrameSeq advances immediately after publication.
internal readonly record struct FoldedGeometryMarks(SceneMutationStamp Scene,long Cameras)
{
    internal static FoldedGeometryMarks Read(long frame)=>
        new(SceneMutationStamp.Read() with { Frame=frame },SceneDb.Cameras.MarkClock);
}
internal enum GraphicsRetirement { Unknown,Pending,Observed,Refused }
internal readonly record struct GraphicsRetirementReceipt(long Epoch,long Frame,long Device,long Signal,
    GraphicsRetirement Status)
{
    internal bool TimelineReached=>Epoch>0&&Device>0&&Signal>0&&Status==GraphicsRetirement.Observed;
    internal bool RendererAuthority=>false;
    internal bool EnforcementEnabled=>false;
}

// Bounded recent-frame receipts, all calls under RenderSnapshot's gate.
// Eviction is unknown, not retirement. No wait or new device query.
internal sealed class GraphicsRetirementHistory
{
    private readonly GraphicsRetirementReceipt[] _rows=new GraphicsRetirementReceipt[8];
    private int _next;
    internal void Reset(){Array.Clear(_rows);_next=0;}
    internal void Arm(in FramePublicationReceipt frame,BackendPresentationStamp screen,ReadOnlySpan<EffectiveViewReceipt> views)
    {
        if(!frame.WorldListAcceptanceObserved||!screen.Valid||frame.Views<0||frame.Views>views.Length)return;
        long signal=0;int n=0;
        for(int i=0;i<frame.Views;i++)
        {
            var v=views[i];if(!v.Valid)continue;
            if(v.Epoch!=frame.Epoch||v.Frame!=frame.Frame||v.Index!=i||v.Screen!=screen||v.GraphicsSignal<=signal)return;
            signal=v.GraphicsSignal;n++;
        }
        if(n!=frame.WorldViews||signal<=0)return;
        _rows[_next]=new(frame.Epoch,frame.Frame,screen.Device,signal,GraphicsRetirement.Pending);
        _next=(_next+1)%_rows.Length;
    }
    internal void Observe(long device,long completed,bool ok)
    {
        for(int i=0;i<_rows.Length;i++)
        {
            var r=_rows[i];
            if(r.Device!=device||r.Status!=GraphicsRetirement.Pending)continue;
            if(!ok||completed<0)_rows[i]=r with { Status=GraphicsRetirement.Refused };
            else if(completed>=r.Signal)_rows[i]=r with { Status=GraphicsRetirement.Observed };
        }
    }
    internal GraphicsRetirementReceipt Find(long epoch,long frame)
    {
        if(epoch<=0)return default;
        foreach(var r in _rows)if(r.Epoch==epoch&&r.Frame==frame)return r;
        return default;
    }
}
#endif
