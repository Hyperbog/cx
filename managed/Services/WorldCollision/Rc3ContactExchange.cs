#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using System.Threading;

namespace CX.Services.WorldCollision;

// Cross-thread COPY, not a live pose certificate. Only immutable numeric
// geometry crosses this boundary. Neither thread retains native addresses.
internal sealed class Rc3ContactWindow
{
    internal Rc3ContactReceipt Receipt {get;}
    internal long Input {get;}
    private readonly SampleBodyBox[] _boxes;
    private readonly MotionTriangle[] _face;
    private readonly CameraEnvelope? _eye,_clear;
    internal Rc3ContactWindow(Rc3ContactReceipt receipt,long input,ReadOnlySpan<SampleBodyBox> boxes,
        MotionTriangle face,CameraEnvelope? eye,CameraEnvelope? clear)
    {
        Receipt=receipt;Input=input;
        _boxes=boxes.ToArray();_face=new[]{face};_eye=eye;_clear=clear;
    }
    internal bool Matches(uint actor,uint area,long epoch,long input,long now,Vector3 root,Vector3 facing)
        =>Input>0&&Input==input&&Receipt.Matches(actor,area,epoch,Receipt.Thread,now,root,facing);
    internal bool Impact(Vector2 delta,bool hostStep)
    {
        float length=delta.Length();
        if(!float.IsFinite(length)||length<.001f||length>(hostStep ? .25f : 1.25f))return false;
        var r=Receipt;
        // Existing-overlap proof includes the full supplied face inventory.
        // A single-face copy cannot certify escape from a corner. The host
        // revalidates the full live candidate; never reconcile a prediction
        // from this narrowed copy of an overlap receipt.
        if(r.Bracket.ReliefWitness.HasValue)return false;
        return ReleaseWallPolicy.TryFind(_boxes,_face,r.Root,r.Root,delta/length,length,r.Height,
            out var bracket,_eye,_clear,routeSelection:true)&&
            (bracket with {Face=r.Bracket.Face})==r.Bracket;
    }
}

// Reference CAS prevents an in-flight producer from republishing across
// a revocation, even if every numerical identity is reused. No waiting,
// locking across native calls, or foreign-thread database inspection.
internal sealed class Rc3ContactExchange
{
    internal sealed record State(Rc3ContactWindow? Window);
    private State _state=new((Rc3ContactWindow?)null);
    internal State Read()=>Volatile.Read(ref _state);
    internal void Revoke()=>Interlocked.Exchange(ref _state,new State(null));
    internal bool Publish(State expected,Rc3ContactWindow value)
        =>ReferenceEquals(Interlocked.CompareExchange(ref _state,new State(value),expected),expected);
    internal bool Current(State state)=>ReferenceEquals(Read(),state);
}

// A native refusal is not an abort receipt and is not permission to replace
// a prediction. Match the exact input and current native path generation.
internal readonly record struct Rc3PredictionStamp(long Input,long Epoch,long Watch,long Generation,
    uint Actor,uint Area,Vector3 Root,Vector3 First,Vector3 Second,int Count)
{
    internal bool SingleEndpoint(out Vector3 goal)
    {
        goal=Count==2&&First==Root?Second:First;
        return Valid&&goal.Z==Root.Z&&(Count==1||First==Root||Second==First);
    }
    internal bool Valid=>Input>0&&Epoch>0&&Watch>0&&Generation>0&&Actor!=0&&Area!=0&&
        Count is 1 or 2&&FiniteWallFace.Finite(Root)&&FiniteWallFace.Finite(First)&&
        (Count==1||FiniteWallFace.Finite(Second));
}
internal sealed record Rc3RefusalReceipt(long Input,long Epoch,long Mutation,long HostCall,long Tick,
    uint Actor,uint Area,Vector3 Root,Vector2 Delta,Rc3ContactWindow Contact,bool UpdateConfirmed=false)
{
    // The nested native line veto is not itself an update completion.
    internal Rc3RefusalReceipt? ConfirmUpdate(long call,uint result,uint refusal,Vector3 start,Vector3 end)
        =>!UpdateConfirmed&&HostCall==call&&result==refusal&&refusal==3&&Root==start&&start==end?
            this with {UpdateConfirmed=true}:null;
    internal bool Matches(in Rc3PredictionStamp recorded,in Rc3PredictionStamp live,long mutation,long now)
        =>UpdateConfirmed&&recorded.Valid&&recorded==live&&Input==live.Input&&Epoch==live.Epoch&&Mutation==mutation&&
        HostCall>0&&now>=Tick&&unchecked((ulong)now-(ulong)Tick)<100&&Actor==live.Actor&&Area==live.Area&&
        Root==live.Root&&Contact.Matches(Actor,Area,Epoch,Input,now,Root,Contact.Receipt.Facing)&&
        Contact.Impact(Delta,true);
    internal bool PredictionConflicts(in Rc3PredictionStamp live)
    {
        Vector3 leg=live.First==Root&&live.Count==2?live.Second:live.First;
        return live.Valid&&live.Input==Input&&live.Epoch==Epoch&&live.Actor==Actor&&
            live.Area==Area&&live.Root==Root&&leg.Z==Root.Z&&Contact.Impact(new(leg.X-Root.X,leg.Y-Root.Y),false);
    }
    // A same-count install must not discard a distinct second leg (which
    // might be a native-selected tangent). Limit to one endpoint or its
    // duplicated/origin-prefixed representation; current proof is separate.
    internal bool CanReconcile(in Rc3PredictionStamp live)
        =>UpdateConfirmed&&live.SingleEndpoint(out _)&&PredictionConflicts(live);
}
#endif
