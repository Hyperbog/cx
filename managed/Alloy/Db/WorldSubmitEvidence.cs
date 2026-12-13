#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Alloy.Db;

[Flags]
internal enum WorldSubmitGap { None=0, Missing=1, Scope=2, Source=4, Projection=8, Sequence=16 }

internal readonly record struct WorldSubmitReceipt(bool Accepted,WorldSubmitGap Gaps,
    Matrix4x4 EffectiveView,Matrix4x4 EffectiveProjection,BackendPresentationStamp Screen=default,long GraphicsSignal=0);

// Scope only the ordered world delegate on its own thread. No backend-global
// counter, auxiliary submit, previous view or GUI pass can serve as evidence.
// Positive means the main VulkanFrame command list's Submit returned true.
internal static class WorldSubmitEvidence
{
    [ThreadStatic] private static State _state;
    private struct State
    {
        internal bool Active;
        internal int Depth, Stage;
        internal WorldSubmitGap Gaps;
        internal Matrix4x4 View, Projection, EffectiveView, EffectiveProjection;
        internal BackendPresentationStamp Screen;
        internal long GraphicsSignal;
    }
    private static bool Finite(in Matrix4x4 m) =>
        float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)&&
        float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)&&
        float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)&&
        float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);

    internal static void Begin(in RenderSnapshot.ViewRec v)
    {
        if(_state.Active)
        { _state.Depth++; _state.Gaps|=WorldSubmitGap.Scope; return; }
        _state=new State { Active=true,Depth=1,View=v.View,Projection=v.Proj,
            Gaps=v.World&&v.Perspective&&Finite(v.View)&&Finite(v.Proj)?0:WorldSubmitGap.Source };
    }
    internal static void Source(in Matrix4x4 view,in Matrix4x4 projection,bool dbMain)
    {
        if(!_state.Active)return;
        if(_state.Stage!=0) _state.Gaps|=WorldSubmitGap.Sequence;
        if(!dbMain||view!=_state.View||projection!=_state.Projection)
            _state.Gaps|=WorldSubmitGap.Source;
        _state.Stage=1;
    }
    internal static void Prepared(in Matrix4x4 view,in Matrix4x4 projection,float jx,float jy)
    {
        if(!_state.Active)return;
        if(_state.Stage!=1) _state.Gaps|=WorldSubmitGap.Sequence;
        var expected=_state.Projection;
        expected.M31+=jx*expected.M34; expected.M32+=jy*expected.M34;
        expected=WorldDepth.Fold(in expected);
        if(view!=_state.View||projection!=expected||!Finite(projection)||!Finite(view)||
            !float.IsFinite(jx)||!float.IsFinite(jy)) _state.Gaps|=WorldSubmitGap.Projection;
        _state.EffectiveView=view;_state.EffectiveProjection=projection;_state.Stage=2;
    }
    internal static void Submitted(in Matrix4x4 view,in Matrix4x4 projection,BackendPresentationStamp screen=default,long graphicsSignal=0)
    {
        if(!_state.Active)return;
        if(_state.Stage!=2) _state.Gaps|=WorldSubmitGap.Sequence;
        if(view!=_state.EffectiveView||projection!=_state.EffectiveProjection)
            _state.Gaps|=WorldSubmitGap.Projection;
        _state.Screen=screen;_state.GraphicsSignal=graphicsSignal;_state.Stage=3;
    }
    internal static WorldSubmitReceipt End()
    {
        if(!_state.Active)return default;
        if(--_state.Depth>0)return new(false,WorldSubmitGap.Scope,default,default);
        var s=_state;_state=default;
        var gaps=s.Gaps|(s.Stage==3?WorldSubmitGap.None:WorldSubmitGap.Missing);
        return new(gaps==0,gaps,s.EffectiveView,s.EffectiveProjection,s.Screen,s.GraphicsSignal);
    }
}
#endif
