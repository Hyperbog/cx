using System;
using System.Threading;
using CX.Services.WorldCollision;

internal static class HostInsertionOverlapFixture
{
    internal static void Check()
    {
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Insertion overlap: "+why);}
        var g=new HostInsertionOverlap();
        long t=g.Enter();Expect(g.Isolated(t),"single entry");
        long nested=g.Enter();Expect(!g.Isolated(t)&&!g.Isolated(nested),"nested entry invalidates both");
        g.Leave();Expect(!g.Isolated(t),"nested return cannot restore candidate");g.Leave();
        t=g.Enter();Expect(g.Isolated(t),"fresh isolated entry");
        var other=new Thread(()=>{g.Enter();g.Leave();});other.Start();other.Join();
        Expect(!g.Isolated(t),"foreign completed writer invalidates");
        g.Leave();long mark=g.Mark;Expect(g.Quiet(mark),"quiet mark");
        g.Enter();g.Leave();Expect(!g.Quiet(mark),"later writer invalidates even after return");
        t=g.Enter();Expect(g.Isolated(t),"new observation");g.Leave();
        var h=new HostInsertionHistoryReference();
        var a=new HostInsertionHistory(1,2,3,4,5,6,new(4,4),new(3,3));
        Expect(h.Add(a)&&h.At(0)==a&&!h.At(0).LiveGenerationOwned&&!h.At(0).NativeAuthority,"historical only");
        Expect(!h.Add(a),"receive replay");
        Expect(h.Add(a with { Receive=2 }),"same local generation numbers under different receive");
        for(int i=3;i<=HostInsertionHistoryReference.Capacity;i++)Expect(h.Add(a with { Receive=i }),"bounded history");
        Expect(!h.Add(a with { Receive=9 })&&h.Count==8&&!h.At(8).Valid,"capacity and no invented history");
        Console.WriteLine($"EFP_HOST_INSERTION_OVERLAP_PASS ({n} assertions, instrumented writer overlap and retrospective identity only)");
    }
}
