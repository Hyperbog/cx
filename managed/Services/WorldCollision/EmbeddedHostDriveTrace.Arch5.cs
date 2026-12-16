#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Threading;
using CX.Engine;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    // Contact observations never feed the release guard. Only sampled
    // meshes are represented. Missing pieces stay unknown.
    private static void ReviewInventory(ReleaseWallGuard.Observation? s,Vector3 root,Vector3 facing,Vector2 delta)
    {
        if(s==null){Rc3Count(Rc3Metric.InventoryMissing);return;}
        long now=Environment.TickCount64;
        if(now<s.Tick||now-s.Tick>=100){Rc3Count(Rc3Metric.InventoryExpired);return;}
        if(root!=s.Root){Rc3Count(Rc3Metric.InventoryRoot);return;}
        if(facing!=s.Facing){Rc3Count(Rc3Metric.InventoryFacing);return;}
        if(s.Faces.Length*(s.Boxes.Length+s.Independent.Length+1)>1344){Rc3Count(Rc3Metric.InventoryBudget);return;}
        var move=new Vector3(delta,0);
        bool direct=false,composed=false,independent=false,eye=false;
        foreach(var t in s.Faces)
        {
            for(int i=0;i<s.Boxes.Length;i++)
            {
                var result=BodyBoxSweep.Classify(new(root+move,root),s.Boxes[i],t);
                if(result==EnvelopeContact.Invalid){Rc3Count(Rc3Metric.InventoryInvalid);return;}
                if(result==EnvelopeContact.Clear)continue;
                if(i<s.Direct)direct=true;else composed=true;
            }
            foreach(var box in s.Independent)
            {
                var result=BodyBoxSweep.Classify(new(root+move,root),box,t);
                if(result==EnvelopeContact.Invalid){Rc3Count(Rc3Metric.InventoryInvalid);return;}
                independent|=result!=EnvelopeContact.Clear;
            }
            if(s.Eye is { } e)
            {
                var result=e.SweepTriangle(t.A,t.B,t.C,move,out _);
                if(result==EnvelopeContact.Invalid){Rc3Count(Rc3Metric.InventoryInvalid);return;}
                eye|=result!=EnvelopeContact.Clear;
            }
        }
        Rc3Count(Rc3Metric.InventoryTested);
        if(s.Direct>0)Rc3Count(Rc3Metric.DirectObserved);
        if(s.Boxes.Length>s.Direct)Rc3Count(Rc3Metric.ComposedObserved);
        if(s.Independent.Length>0)Rc3Count(Rc3Metric.IndependentObserved);
        if(s.Eye.HasValue)Rc3Count(Rc3Metric.EyeObserved);
        if(independent)Rc3Count(Rc3Metric.IndependentContact);
        if(direct)Rc3Count(Rc3Metric.DirectContact);
        if(composed)Rc3Count(Rc3Metric.ComposedContact);
        if(eye)Rc3Count(Rc3Metric.EyeContact);
    }

    // Short consecutive bursts around filtered decisions. Input numbers are
    // local associations only. A wire attempt need not have been delivered.
    [ThreadStatic] private static long _traceInput,_traceNext;
    [ThreadStatic] private static int _traceLeft;
    private static int _traceLines;
    private static void SlideRow(long input,string detail)
    {
        if(Interlocked.Increment(ref _traceLines)<=512)
            _log?.Info($"[arch5-slide] tick={Environment.TickCount64} input={input} {detail}");
    }
    private static bool Tracing(long input)=>input>0&&input==_traceInput&&Volatile.Read(ref _traceLines)<512;
    private static void TraceDecision(long input,nint player,GroundInputChoice? choice)
    {
        _traceInput=0;
        if(!_rc3Ready||choice is not { } c||Volatile.Read(ref _traceLines)>=512)return;
        try
        {
            long now=Environment.TickCount64;
            if(_traceLeft==0&&now>=_traceNext&&c.Kind is GroundInputKind.Axis or GroundInputKind.ContactTangent or GroundInputKind.Stopped)
            {_traceLeft=24;_traceNext=now+3000;}
            if(_traceLeft==0)return;
            --_traceLeft;_traceInput=input;
            var obj=new CNWCObject(player);var creature=new CNWCCreature(player);
            var wish=CameraDriveService.RequestedAxes;
            SlideRow(input,FormattableString.Invariant($"event=decision wish={wish.X},{wish.Y} chosen={c.Forward},{c.Side} kind={c.Kind} root={obj.Position} desired={creature.DesiredPos} correction={creature.CorrectionMs} anim={obj.Animation}"));
        }
        catch(Exception){_traceInput=0;}
    }
    private static void TraceWire(ushort heading,byte sequence,byte flags)
    {
        try{if(Tracing(_client.Input.Serial))SlideRow(_client.Input.Serial,$"event=attempt heading={heading} sequence={sequence} flags={flags}");}
        catch(Exception){}
    }
    private static void TraceReturn(bool changed)
    {
        try
        {
            var c=_client;
            if(!Tracing(c.Input.Serial)||c.Actor==0||CameraService.PlayerCreature()!=c.Actor)return;
            var obj=new CNWCObject(c.Actor);var creature=new CNWCCreature(c.Actor);
            var p=_rc3Prediction;
            SlideRow(c.Input.Serial,FormattableString.Invariant($"event=return sent_stamp_changed={changed} root={obj.Position} desired={creature.DesiredPos} correction={creature.CorrectionMs} anim={obj.Animation} prediction={p.Valid} count={p.Count} first={p.First} second={p.Second}"));
        }
        catch(Exception){}
    }
    private static void TraceHost(long input,long call,uint result,Vector3 start,Vector3 end,PredictionOutcome outcome)
    {
        try{if(Tracing(input))SlideRow(input,FormattableString.Invariant($"event=host call={call} result={result} start={start} end={end} comparison={outcome}"));}
        catch(Exception){}
    }
}
#endif
