#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using System.Text;

namespace CX.Services.WorldCollision;

// One fixed-size accumulator per native phase. No unbounded history, no
// global trace cutoff, and no dependence on log retention for totals.
internal sealed class CameraMotionStatistics
{
    private readonly object _gate=new();
    private readonly long[] _decisions=new long[5], _reasons=new long[13];
    private readonly Evidence?[] _first=new Evidence?[5], _last=new Evidence?[5];
    private Evidence? _firstRetreat,_lastRetreat;
    private long _total,_nativeOne,_errors,_nextReport,_lastReported;
    private double _sumUs,_maxUs;
    private readonly record struct Evidence(long Tick,long Frame,ulong Epoch,long Native,
        Vector3 Actual,Vector3 Start,Vector3 End,Vector3 Suggested,string? Reason);

    // Stable bucket IDs, including an explicit unknown reason bucket.
    private static readonly string[] Reasons=["none","retreat","tangent","inward_contact",
        "unknown_clear_side","no_snapshot","superseded","superseded_during_query",
        "expired","outside_coverage","history_unverified","invalid_sweep","other"];
    private static int ReasonIndex(string? reason) => reason switch
    {
        null=>0, "retreat"=>1, "tangent"=>2, "inward_contact"=>3, "unknown_clear_side"=>4,
        "no_snapshot"=>5, "superseded"=>6, "superseded_during_query"=>7, "expired"=>8,
        "outside_coverage"=>9, "history_unverified"=>10, "invalid_sweep"=>11,_=>12
    };

    internal string? Record(long now,long frame,ulong epoch,long native,Vector3 actual,
        Vector3 start,Vector3 end,MotionResult result,double us)
    {
        lock(_gate)
        {
            int i=(int)result.Decision, r=ReasonIndex(result.Reason);
            var evidence=new Evidence(now,frame,epoch,native,actual,start,end,result.Endpoint,result.Reason);
            bool first=_decisions[i]==0 || _reasons[r]==0;
            _decisions[i]++; _reasons[r]++; _total++;
            if(native==1) _nativeOne++;
            _sumUs+=us; _maxUs=Math.Max(_maxUs,us);
            _first[i]??=evidence; _last[i]=evidence;
            if(result.Decision==MotionDecision.ContactEscape && result.Reason=="retreat")
            { _firstRetreat??=evidence; _lastRetreat=evidence; }
            return first || now>=_nextReport ? Report(now) : null;
        }
    }

    internal string? Error(long now)
    {
        lock(_gate) { _errors++; return _errors==1 || now>=_nextReport ? Report(now) : null; }
    }

    internal string? Flush(long now)
    {
        lock(_gate) return _total+_errors!=_lastReported ? Report(now) : null;
    }

    private string Report(long now)
    {
        _nextReport=now+1000; _lastReported=_total+_errors;
        var s=new StringBuilder(FormattableString.Invariant(
            $"tick_ms={now} total={_total} errors={_errors} native_eq1={_nativeOne} mean_us={(_total==0?0:_sumUs/_total):F2} max_us={_maxUs:F2}"));
        for(int i=0;i<_decisions.Length;i++) s.Append(' ').Append((MotionDecision)i).Append('=').Append(_decisions[i]);
        for(int i=0;i<_reasons.Length;i++) if(_reasons[i]!=0) s.Append(" reason_").Append(Reasons[i]).Append('=').Append(_reasons[i]);
        // First and latest significant evidence survive rotation in every
        // cumulative report. Host-step coordinates are observed native motion,
        // not a prediction of what the engine might do.
        Append(s,"first_limited",_first[(int)MotionDecision.Limited]);
        Append(s,"first_contact",_first[(int)MotionDecision.InitialContact]);
        Append(s,"first_retreat",_firstRetreat); Append(s,"last_retreat",_lastRetreat);
        Append(s,"last_clear",_last[(int)MotionDecision.Clear]);
        return s.ToString();
    }

    private static void Append(StringBuilder s,string label,Evidence? value)
    {
        if(value is not { } e) return;
        s.Append(FormattableString.Invariant(
            $" {label}=[tick:{e.Tick},frame:{e.Frame},epoch:{e.Epoch},native:{e.Native},actual:{e.Actual},start:{e.Start},end:{e.End},suggested:{e.Suggested},reason:{e.Reason??"none"}]"));
    }
}
#endif
