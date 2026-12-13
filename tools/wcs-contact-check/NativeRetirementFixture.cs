using System;
using CX.Services.WorldCollision;
using static CX.Services.WorldCollision.RetirementEdge;

internal static class NativeRetirementFixture
{
    internal static void Check()
    {
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Native retirement: "+why);}
        var scope=new RetirementScope(1,2,3,4,5,6,7);
        var l=new NativeRetirementLedger(scope);long serial=0;
        bool Add(RetirementEdge edge,long id=0,long related=0,int code=0,int thread=0,long skip=0)
        {
            bool client=edge is Input or Attempt or InputEnd or Stop or NotSent or PathInstall or PathRetire or Apply or CorrectionEnd or ClientSeal or QuietLocal;
            serial+=1+skip;return l.Add(new(scope,serial,thread==0?(client?6:7):thread,edge,id,related,code));
        }
        void Reset(){l=new(scope);serial=0;}
        void E(RetirementEdge edge,long id=0,long related=0,int code=0)=>Expect(Add(edge,id,related,code),edge.ToString());
        void Send(long input,long attempt,int wire){E(Input,input);E(Attempt,attempt,input,wire);E(InputEnd,input);}
        void ReceiveNode(long attempt,long node,int wire){E(Receive,attempt,code:wire);E(Insert,node,attempt);E(ReceiveEnd,attempt,code:1);}
        void Retire(long node,int result=3){E(AiBegin,node);E(AiEnd,node,1,result);E(DispatchRetire,node);}
        void Start(){Reset();Send(10,11,255);ReceiveNode(11,21,255);E(Stop,12);}
        void Finish(){E(HostSeal,12);E(Emit,31,12,0);E(Apply,31,code:1);E(CorrectionEnd,31);E(ClientSeal,12);}
        Send(10,11,255);Send(12,13,0);E(PathInstall,41,11);E(Stop,14);
        ReceiveNode(11,21,255);ReceiveNode(13,22,0);
        E(AiBegin,21);E(Continuation,23,21);E(AiEnd,21,1,2);E(DispatchRetire,21);
        Expect(l.Review.LiveActions==2&&!l.Review.DeclaredComplete,"parent retirement leaves child and second command");
        var lineage=l.Lineage(23);
        Expect(lineage.Valid&&lineage.Parent==21&&lineage.Attempt==11&&lineage.Input==10&&lineage.Wire==255&&
            !lineage.Retired&&!lineage.NativeAttested&&l.Lineage(21).Retired,"persistent continuation provenance");
        Expect(l.Lineage(22).Parent==0&&l.Lineage(22).Attempt==13&&l.Lineage(22).Wire==0,"independent command lineage");
        E(Abort,0);E(Abort,23);E(QuietLocal);
        Expect(l.Review.LiveActions==2&&l.Review.PathPending,"abort and quiet do not retire");
        Retire(22);E(AiBegin,23);E(AiEnd,23,0,1);E(DispatchRetain,23);
        Expect(l.Review.LiveActions==1,"ongoing result retained");
        Retire(23);Expect(l.Review.RootChangedReturns==3,"terminal returns can include movement");
        E(Emit,30,13,0);E(HostSeal,14);E(Emit,31,14,0);
        E(Apply,30);E(Apply,31,code:1);E(PathRetire,41);
        Expect(l.Review.PendingUpdates==1&&!l.Review.DeclaredComplete,"correction not retired");
        E(CorrectionEnd,31);E(ClientSeal,14);
        Expect(l.Review.DeclaredComplete&&!l.Review.ResidualAuthority&&!l.Review.RouteAuthority&&
            !l.Review.ReplacementEnabled&&l.Review.Legacy==LegacyCorrectionGroup.All,"synthetic closure only");
        Expect(!Add(QuietLocal)&&!l.Review.DeclaredComplete,"late event invalidates closure");
        Start();E(AiBegin,21);E(AiEnd,21,1,3);
        Expect(!Add(HostSeal,12)&&l.Review.LiveActions==1,"return before cleanup");
        Start();E(Abort,0);Expect(!Add(HostSeal,12),"no-match abort is not drain");
        Start();E(AiBegin,21);E(Continuation,22,21);
        Expect(!Add(AiEnd,21,code:3),"continuation requires arrival result");
        Start();E(AiBegin,21);Expect(!Add(Continuation,21,21),"generation reuse");
        Start();Expect(!Add(Receive,11,code:255),"replayed receive");
        Start();Expect(!Add(QuietLocal,thread:7)&&l.Review.Fault==RetirementFault.Scope,"wrong producer thread");
        Start();Expect(!Add(QuietLocal,skip:1)&&l.Review.Fault==RetirementFault.Order,"lost ordinal");
        Start();Expect(!Add(Revoke)&&l.Review.LiveActions==1,"revocation preserves outstanding work");
        Start();Expect(!Add(Takeover)&&l.Review.Fault==RetirementFault.Takeover,"server takeover");
        Start();Expect(!Add(Lost)&&l.Review.Fault==RetirementFault.Lost,"reported evidence loss");
        Reset();Send(10,11,0);E(Stop,12);Expect(!Add(HostSeal,12),"missing delivery unresolved");
        Reset();Send(10,11,0);E(NotSent,11);E(Stop,12);Finish();
        Expect(l.Review.DeclaredComplete,"explicit not-sent declaration");
        Reset();Send(10,11,0);E(Receive,11);E(ReceiveEnd,11);E(Stop,12);Finish();
        Expect(l.Review.DeclaredComplete,"explicit no insertion declaration");
        Start();E(CancelRetire,21);E(HostSeal,12);E(Emit,31,12);
        Expect(!Add(ClientSeal,12),"unapplied replication");
        Start();E(CancelRetire,21);E(Emit,30,11);E(HostSeal,12);E(Emit,31,12);
        Expect(!Add(Apply,31),"out of order apply even with zero wire byte");
        Start();E(PathInstall,41,11);Expect(!Add(PathInstall,42,11),"path replacement needs retirement");
        Start();Expect(!Add(Input,13),"resume requires new scope, not silent reset");
        Start();Retire(21);Finish();Expect(l.Review.DeclaredComplete,"normal terminal sequence");
        Reset();E(Input,10);
        for(int i=1;i<=NativeRetirementLedger.MaxAttempts;i++)E(Attempt,i,10,i);
        Expect(!Add(Attempt,17,10,17)&&l.Review.Fault==RetirementFault.Budget,"bounded attempt capacity");
        Reset();Expect(!l.Add(new(scope with { Epoch=9 },1,6,Input,10))&&l.Review.Fault==RetirementFault.Scope,"stale epoch");
        Reset();Send(10,11,0);Send(12,13,0);
        Expect(l.Candidate(scope,0).Kind==RetirementReceiveMatch.Ambiguous&&
            l.Candidate(scope,0).Attempt==0,"duplicate wire byte cannot select latest");
        E(NotSent,11);
        var candidate=l.Candidate(scope,0);
        Expect(candidate.Kind==RetirementReceiveMatch.Candidate&&candidate.Attempt==13&&
            !candidate.DeliveryAttested,"unique byte still candidate only");
        Expect(l.Candidate(scope,255).Kind==RetirementReceiveMatch.None,"no matching attempt");
        Expect(l.Candidate(scope with { Watch=8 },0).Kind==RetirementReceiveMatch.Invalid,"wrong watch");
        ReceiveNode(13,21,0);
        Expect(l.Candidate(scope,0).Kind==RetirementReceiveMatch.None,"resolved attempt no longer pending");
        E(AiBegin,21);E(Continuation,22,21);E(AiEnd,21,code:2);E(DispatchRetire,21);
        E(AiBegin,22);E(Continuation,23,22);E(AiEnd,22,code:2);E(DispatchRetire,22);
        Expect(l.Lineage(23).Parent==22&&l.Lineage(23).Attempt==13&&l.Lineage(23).Input==12&&
            l.Lineage(22).Retired&&!l.Lineage(23).Retired,"multi-generation ancestry");
        Expect(!l.Lineage(99).Valid,"unknown node");
        Expect(!default(RetirementReview).ReplacementEnabled&&default(RetirementReview).Legacy==LegacyCorrectionGroup.All,"default retains legacy");
        Console.WriteLine($"EFP_NATIVE_RETIREMENT_LEDGER_PASS ({n} assertions, declared edges only, no authority)");
    }
}
