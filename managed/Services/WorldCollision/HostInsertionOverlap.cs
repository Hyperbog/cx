#if CX_CONTACT_CAPTURE
using System;
using System.Threading;

namespace CX.Services.WorldCollision;

// Counts only instrumented AddTail boundaries, including unrelated lists.
// Never blocks native execution. A concurrent/nested entry poisons the sample.
internal sealed class HostInsertionOverlap
{
    private long _serial;
    private int _active;
    internal long Enter()
    {
        Interlocked.Increment(ref _active);
        return Interlocked.Increment(ref _serial);
    }
    internal void Leave()
    {
        Interlocked.Increment(ref _serial);
        Interlocked.Decrement(ref _active);
    }
    internal bool Isolated(long token)=>token>0&&Interlocked.Read(ref _serial)==token&&
        Volatile.Read(ref _active)==1&&Interlocked.Read(ref _serial)==token;
    internal long Mark=>Interlocked.Read(ref _serial);
    internal bool Quiet(long mark)=>mark>0&&Interlocked.Read(ref _serial)==mark&&
        Volatile.Read(ref _active)==0&&Interlocked.Read(ref _serial)==mark;
}

// Retrospective evidence only: never stores native addresses or live
// allocation identities. IDs are local to a single observed receive.
internal readonly record struct HostInsertionHistory(long Receive,long Epoch,uint Actor,uint Area,
    int ClientThread,int HostThread,HostLifetimeId Wrapper,HostLifetimeId Payload)
{
    internal bool Valid=>Receive>0&&Epoch>0&&Actor!=0&&Area!=0&&ClientThread>0&&HostThread>0&&
        Wrapper.Valid&&Payload.Valid&&Wrapper!=Payload;
    internal bool LiveGenerationOwned=>false;
    internal bool NativeAuthority=>false;
}
internal sealed class HostInsertionHistoryReference
{
    internal const int Capacity=8;
    private readonly object _gate=new();
    private readonly HostInsertionHistory[] _rows=new HostInsertionHistory[Capacity];
    private int _count;
    internal bool Add(HostInsertionHistory value)
    {
        lock(_gate)
        {
            if(!value.Valid||_count==Capacity)return false;
            for(int i=0;i<_count;i++)if(_rows[i].Receive==value.Receive)return false;
            _rows[_count++]=value;return true;
        }
    }
    internal int Count { get { lock(_gate)return _count; } }
    internal HostInsertionHistory At(int index)
    {lock(_gate)return index>=0&&index<_count?_rows[index]:default;}
}
#endif
