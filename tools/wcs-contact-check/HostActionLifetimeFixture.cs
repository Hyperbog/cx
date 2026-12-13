using System;
using CX.Services.WorldCollision;
using static CX.Services.WorldCollision.HostActionEdge;

internal static class HostActionLifetimeFixture
{
    internal static void Check()
    {
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Host action lifetime: "+why);}
        var scope=new RetirementScope(1,2,3,4,5,6,7);
        var a=new HostLifetimeId(1,100);var b=new HostLifetimeId(2,200);
        var w=new HostLifetimeId(1,300);var x=new HostLifetimeId(2,400);
        var l=new HostActionLifetimeReference(scope);long serial=0;
        bool Add(HostActionEdge edge,HostLifetimeId action=default,HostLifetimeId wrapper=default,long parent=0,int result=0,int thread=7,long skip=0)
        {serial+=1+skip;return l.Add(new(scope,serial,thread,edge,action,wrapper,parent,result));}
        void E(HostActionEdge edge,HostLifetimeId action=default,HostLifetimeId wrapper=default,long parent=0,int result=0)
            =>Expect(Add(edge,action,wrapper,parent,result),edge.ToString());
        void Reset(){l=new(scope);serial=0;E(OpenEmpty);}
        void Start(){Reset();E(InsertTail,a,w);}
        void Execute(){Start();E(PopHead,a,w);E(Activate,a);}
        void Return(int result){E(AiReturn,a,result:result);E(ActiveClear,a);}
        void Finish(HostLifetimeId node){E(ParametersCleaned,node);E(PayloadDestroyed,node);}
        Expect(!l.Review.DeclaredEmpty,"unopened is unknown");
        Start();E(PopHead,a,w);
        Expect(l.Review.Queued==0&&l.Review.Outstanding==1&&!l.Review.DeclaredEmpty,"wrapper removal is not retirement");
        E(Activate,a);Return(1);
        var reusedWrapper=new HostLifetimeId(2,w.Slot);
        E(ReinsertHead,a,reusedWrapper);
        Expect(l.History(1).Action==a&&l.History(1).Wrapper==reusedWrapper&&l.Review.Outstanding==1,"new wrapper same payload");
        E(PopHead,a,reusedWrapper);E(Activate,a);Return(3);
        E(ParametersCleaned,a);Expect(!l.Review.DeclaredEmpty,"parameter cleanup precedes free");
        E(PayloadDestroyed,a);Expect(l.Review.DeclaredEmpty,"declared complete destruction");
        var reusedAction=new HostLifetimeId(2,a.Slot);
        E(InsertTail,reusedAction,new(3,w.Slot));Expect(l.History(1).Phase==HostActionPhase.Destroyed&&
            l.History(2).Phase==HostActionPhase.Queued,"same slot new action generation");
        Expect(!Add(PayloadDestroyed,a)&&l.Review.Outstanding==1,"stale free cannot retire newer action");
        Execute();E(InsertTail,b,x,parent:1);E(AbortHead,b,x);
        Expect(l.History(1).Aborts==0&&l.History(2).Aborts==1,"abort affects queue head, not active payload");
        Return(2);Finish(a);Expect(l.Review.Outstanding==1&&!l.Review.DeclaredEmpty&&l.History(2).Parent==1,"continuation survives parent");
        E(CancelDecision,b,x,result:0);Expect(l.Review.Queued==1,"refused clear keeps wrapper");
        E(CancelDecision,b,x,result:1);E(CancelDetach,b,x);
        Expect(l.Review.Queued==0&&l.Review.Outstanding==1,"cancel detach not free");
        Finish(b);Expect(l.Review.DeclaredEmpty&&!l.Review.NativeAuthority&&!l.Review.ReplacementEnabled&&
            l.Review.Legacy==LegacyCorrectionGroup.All,"declared closure only");
        Execute();E(AbortHead);Expect(l.History(1).Aborts==0&&l.Review.Outstanding==1,"empty queued head while active");
        Expect(!Add(AbortHead,a,w),"abort cannot target active payload");
        Start();Expect(!Add(InsertTail,new(2,a.Slot),x),"live action slot alias");
        Start();Expect(!Add(InsertTail,b,new(2,w.Slot)),"live wrapper slot alias");
        Start();Expect(!Add(PopHead,a,x),"wrong wrapper");
        Execute();Return(1);Expect(!Add(ParametersCleaned,a),"ongoing cannot clean as terminal");
        Execute();Return(3);Expect(!Add(PayloadDestroyed,a),"missing parameter cleanup");
        Execute();Return(3);Expect(!Add(ReinsertHead,a,x),"terminal cannot reinsert");
        Execute();E(InsertTail,b,x,parent:1);Expect(!Add(AiReturn,a,result:3),"continuation must arrive");
        Execute();Expect(!Add(InsertTail,b,x),"unsupported unrelated nested insertion");
        Start();E(CancelDecision,a,w,result:0);Expect(!Add(CancelDetach,a,w),"refused cancel cannot detach");
        Start();E(CancelDecision,a,w,result:1);Expect(!Add(AbortHead,a,w),"interleaving cancel refused");
        Start();Expect(!Add(Revoke)&&l.Review.Outstanding==1&&!l.Review.DeclaredEmpty,"revocation retains work");
        Start();Expect(!Add(Lost)&&l.Review.Fault==RetirementFault.Lost,"evidence loss");
        Start();Expect(!Add(AbortHead,a,w,thread:6)&&l.Review.Fault==RetirementFault.Scope,"wrong thread");
        Start();Expect(!Add(AbortHead,a,w,skip:1)&&l.Review.Fault==RetirementFault.Order,"lost ordinal");
        Reset();for(int i=1;i<=HostActionLifetimeReference.MaxActions;i++)E(InsertTail,new(i,i),new(i,i+100));
        Expect(!Add(InsertTail,new(33,33),new(33,133))&&l.Review.Fault==RetirementFault.Budget,"bounded action history");
        Expect(!default(HostActionReview).NativeAuthority&&default(HostActionReview).Legacy==LegacyCorrectionGroup.All,"default retains group");
        Console.WriteLine($"EFP_HOST_ACTION_LIFETIME_PASS ({n} assertions, declared wrapper and payload lifetimes, no authority)");
    }
}
