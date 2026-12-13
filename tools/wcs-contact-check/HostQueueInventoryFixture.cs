using System;
using CX.Services.WorldCollision;
using static CX.Services.WorldCollision.HostQueueWrite;

internal static class HostQueueInventoryFixture
{
    internal static void Check()
    {
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Host queue inventory: "+why);}
        var key=new HostQueueKey(new(1,2,3,4,5,6,7),new(1,900),new(1,901));
        var a=new HostQueuePayload(new(1,100),0x33u);var b=new HostQueuePayload(new(2,200),0x33u);
        var w=new HostLifetimeId(1,300);var x=new HostLifetimeId(2,400);var y=new HostLifetimeId(3,500);
        var empty=Array.Empty<HostQueueRow>();
        HostQueueRow[] Rows(params (HostLifetimeId W,HostQueuePayload P)[] pairs)
        {
            var r=new HostQueueRow[pairs.Length];
            for(int i=0;i<r.Length;i++)r[i]=new(pairs[i].W,pairs[i].P,i==0?default:pairs[i-1].W,
                i+1==r.Length?default:pairs[i+1].W);
            return r;
        }
        HostQueueHeader Header(HostQueueRow[] r,HostQueuePayload active=default)=>new(key,r.Length,
            r.Length==0?default:r[0].Wrapper,r.Length==0?default:r[^1].Wrapper,active);
        var l=new HostQueueInventoryReference(key);var current=empty;HostQueuePayload active=default;
        void Reset(){l=new(key);current=empty;active=default;Expect(l.Open(Header(empty),empty,7),"open empty");}
        long Begin(HostQueueWrite k,HostQueuePayload p,HostLifetimeId anchor=default)
            =>l.Begin(Header(current,active),current,7,new(k,p,anchor));
        void Write(HostQueueWrite k,HostQueuePayload p,HostQueueRow[] after,HostLifetimeId anchor=default,
            HostLifetimeId receipt=default,HostQueuePayload next=default)
        {
            long t=Begin(k,p,anchor);Expect(t>0&&l.Review.Busy&&!l.Review.Observed,"mutation entry invalidates");
            Expect(l.Finish(t,Header(after,next),after,7,receipt),k.ToString());
            current=after;active=next;Expect(l.Review.Observed&&!l.Review.Busy,"stable declared sample");
        }
        void Start(){Reset();Write(Tail,a,Rows((w,a)),receipt:w);}
        Expect(!l.Review.Observed,"unopened");
        Start();Write(Before,b,Rows((x,b),(w,a)),anchor:w,receipt:x);
        Write(Remove,b,Rows((w,a)),anchor:x,receipt:b.Id);
        Write(Activate,b,current,next:b);
        Expect(l.Review.Active&&l.Review.TrackedPayloads==2,"active independent of queue");
        Write(ClearActive,b,current);
        Write(ReinsertHead,b,Rows((y,b),(w,a)),receipt:y);
        Write(Remove,b,Rows((w,a)),anchor:y,receipt:b.Id);
        Write(Remove,a,empty,anchor:w,receipt:a.Id);
        Expect(l.Review.Queued==0&&l.Review.TrackedPayloads==2&&!l.Review.RetirementAttested&&
            !l.Review.NativeAuthority&&!l.Review.ReplacementEnabled,"empty is not destroyed");
        Reset();Expect(!l.Open(Header(empty),empty,7),"cannot reopen");
        Start();var bad=Rows((w,a));bad[0]=bad[0] with { Next=w };
        Expect(!l.Observe(Header(bad),bad,7),"cycle or broken tail");
        Start();var mixed=Rows((w,a with { Type=1 }));
        Expect(!l.Observe(Header(mixed),mixed,7),"non-drive writer unsupported");
        Start();var swapped=Rows((new HostLifetimeId(2,w.Slot),a));
        Expect(!l.Observe(Header(swapped),swapped,7),"same count/slot new generation outside mutation");
        Start();long token=Begin(Remove,a,w);
        Expect(token>0&&!l.Observe(Header(current),current,7),"reentry while busy");
        Start();token=Begin(Remove,a,w);
        Expect(!l.Finish(token+1,Header(empty),empty,7,a.Id),"wrong completion token");
        Start();token=Begin(Remove,a,w);
        Expect(!l.Finish(token,Header(empty),empty,7,b.Id),"wrong returned payload");
        Start();token=Begin(Tail,b);
        Expect(!l.Finish(token,Header(Rows((x,b),(w,a))),Rows((x,b),(w,a)),7,x),"unexpected order");
        Start();Expect(!l.Observe(Header(current),current,6)&&l.Review.Fault==RetirementFault.Scope,"foreign thread");
        Start();Expect(!l.Observe(Header(current) with { Key=key with { List=new(2,901) } },current,7),"reused list identity");
        Start();l.Lose();Expect(!l.Review.Observed&&l.Review.Queued==1,"unknown writer preserves history");
        Start();l.Revoke();Expect(l.Review.Fault==RetirementFault.Revoked&&!l.Review.Observed,"revocation");
        Start();Write(Remove,a,empty,anchor:w,receipt:a.Id);
        token=Begin(FreshHead,new(new(2,a.Id.Slot),0x33u));
        var alias=Rows((x,new HostQueuePayload(new(2,a.Id.Slot),0x33u)));
        Expect(!l.Finish(token,Header(alias),alias,7,x),"detached payload slot not reusable without destruction proof");
        Start();Write(FreshHead,b,Rows((x,b),(w,a)),receipt:x);
        Expect(l.Review.TrackedPayloads==2,"new head distinct from reinsertion");
        Reset();var many=new HostQueueRow[33];
        Expect(!l.Observe(Header(many),many,7)&&l.Review.Fault==RetirementFault.Budget,"bounded inventory");
        Expect(!default(HostQueueInventoryReview).NativeAuthority&&default(HostQueueInventoryReview).Legacy==LegacyCorrectionGroup.All,"default retains legacy");
        Console.WriteLine($"EFP_HOST_QUEUE_INVENTORY_PASS ({n} assertions, declared inventory and mutation, no authority)");
    }
}
