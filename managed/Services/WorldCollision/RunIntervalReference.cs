#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Observed single-run queue generation, not the engine's pointer token.
// Same-generation comparisons still require complete state and time agreement.
internal readonly record struct RunIntervalState(long Generation,int Count,int Flags,
    float Rate,float Blend,float PositionScale,int Done,float Previous,float Time,float Length);

internal static class RunIntervalReference
{
    private static bool Valid(RunIntervalState s)=>s.Generation>0&&s.Count==1&&
        // Only plain or no-fade-in or looping runs; a loop crossing refuses
        // separately. Unknown flag bits are not silently accepted.
        (s.Flags&~6)==0&&s.Done==0&&s.Blend==1f&&float.IsFinite(s.Rate)&&s.Rate>=0&&
        float.IsFinite(s.PositionScale)&&float.IsFinite(s.Length)&&s.Length>=0&&
        float.IsFinite(s.Time)&&s.Time>=0&&s.Time<=s.Length;
    internal static bool Continuous(RunIntervalState before,RunIntervalState posed,
        RunIntervalState current,int poseCalls)
    {
        return poseCalls==1&&Valid(before)&&Valid(posed)&&Valid(current)&&
            before.Generation==posed.Generation&&before.Flags==posed.Flags&&
            before.Rate==posed.Rate&&before.PositionScale==posed.PositionScale&&
            before.Length==posed.Length&&posed.Previous==before.Time&&posed.Time>=before.Time&&
            posed==current;
    }
}
#endif
