#if CX_CONTACT_CAPTURE
using System.Numerics;

namespace CX.Services.WorldCollision;

// One historical client prediction versus one completed host update.
// No delivery association, correction, inferred clearance or path ownership.
internal enum PredictionOutcome
{
    Missing, Stale, DifferentFloor, DifferentRoot, MultipleLegs, StationaryPlan,
    Refused, NoTravel, MovedOnRefusal, Endpoint, Partial, Beyond, Redirected, Invalid
}

internal static class Rc3PredictionReview
{
    internal static PredictionOutcome Compare(in Rc3PredictionStamp saved,in Rc3PredictionStamp current,
        NativePathFence before,NativePathFence after,long input,long epoch,uint actor,uint area,
        Vector3 start,Vector3 end,bool refused)
    {
        if(!saved.Valid)return PredictionOutcome.Missing;
        if(saved!=current||saved.Input!=input||saved.Epoch!=epoch||saved.Actor!=actor||
            saved.Area!=area||before!=after||before.Busy||before.Epoch!=epoch||
            before.Watch!=saved.Watch||before.Mutation!=saved.Generation)return PredictionOutcome.Stale;
        if(!FiniteWallFace.Finite(start)||!FiniteWallFace.Finite(end)||start.Z==-6f)
            return PredictionOutcome.Invalid;
        if(start.Z!=saved.Root.Z||start.Z!=end.Z||saved.First.Z!=start.Z||
            (saved.Count==2&&saved.Second.Z!=start.Z))return PredictionOutcome.DifferentFloor;
        if(start!=saved.Root)return PredictionOutcome.DifferentRoot;
        if(!saved.SingleEndpoint(out var goal))return PredictionOutcome.MultipleLegs;
        if(goal==start)return PredictionOutcome.StationaryPlan;
        if(refused)return end==start?PredictionOutcome.Refused:PredictionOutcome.MovedOnRefusal;
        if(end==start)return PredictionOutcome.NoTravel;
        if(end==goal)return PredictionOutcome.Endpoint;
        // Compare represented XY values without snapping or widening the path.
        double x=(double)goal.X-start.X,y=(double)goal.Y-start.Y;
        double u=(double)end.X-start.X,v=(double)end.Y-start.Y;
        double dot=x*u+y*v;
        if(x*v!=y*u||dot<=0)return PredictionOutcome.Redirected;
        return dot<x*x+y*y?PredictionOutcome.Partial:PredictionOutcome.Beyond;
    }
}
#endif
