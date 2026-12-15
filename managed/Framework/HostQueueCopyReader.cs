#if CX_CONTACT_CAPTURE
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CX.Services.WorldCollision;

namespace CX.Framework;

internal readonly record struct HostQueueCopyLayout(int List,int Active,int Head,int Tail,int Count,
    int Prev,int Next,int Payload,int Type)
{
    private static bool Fits(int offset,int width,int size)=>offset>=0&&offset<=size-width&&offset%width==0;
    internal bool Valid=>Fits(List,8,0x248)&&Fits(Active,8,0x248)&&List!=Active&&
        Fits(Head,8,24)&&Fits(Tail,8,24)&&Fits(Count,4,24)&&Head!=Tail&&
        (Count<Head||Count>=Head+8)&&(Count<Tail||Count>=Tail+8)&&
        Fits(Prev,8,24)&&Fits(Next,8,24)&&Fits(Payload,8,24)&&Prev!=Next&&Prev!=Payload&&Next!=Payload&&Fits(Type,4,160);
}
internal enum HostQueueCopyKind { Owner,List,Wrapper,Payload }
internal readonly record struct HostQueueCopyStamp(HostQueueKey Key,int Thread,ulong Owner,long Mutation,bool Busy)
{
    internal bool Valid=>Key.Valid&&Thread==Key.Scope.HostThread&&Owner!=0&&Mutation>=0&&!Busy;
}
// Source owns actual lifetime, thread and writer guarantees. TryCopy must
// fill the entire destination or return false; identities are supplied by
// a separate generation producer, never synthesized from address equality.
internal interface IHostFieldSource
{
    bool TryCopy(ulong address,Span<byte> destination);
}
internal interface IHostQueueCopySource : IHostFieldSource
{
    bool TryStamp(out HostQueueCopyStamp stamp);
    bool TryIdentity(HostQueueCopyKind kind,ulong address,out HostLifetimeId id);
}
internal enum HostQueueCopyStatus { Unavailable,Observed,Layout,Scope,Read,Inventory,Changed,Fault }

internal enum ActiveDriveStatus { Invalid, ReadFailed, Missing, Different, WrongType, BadSequence, BadRemaining, Rebuilding, Changed, Observed }
internal readonly record struct ActiveDriveSample(int Sequence,int Remaining);

internal static class HostQueueCopyReader
{
    private static bool Address(ulong a)=>a>=0x10000&&a<=0x00007fffffffffffUL&&(a&7)==0;
    private static bool Read(IHostFieldSource source,ulong address,int offset,Span<byte> data)
        =>Address(address)&&offset>=0&&address<=0x00007fffffffffffUL-(ulong)offset-(ulong)(data.Length-1)&&
            source.TryCopy(address+(ulong)offset,data);
    private static bool Ptr(IHostQueueCopySource s,ulong a,int off,out ulong value)
    {
        value=0;Span<byte> bytes=stackalloc byte[8];
        if(!Read(s,a,off,bytes))return false;
        value=BinaryPrimitives.ReadUInt64LittleEndian(bytes);return value==0||Address(value);
    }
    private static bool U32(IHostQueueCopySource s,ulong a,int off,out uint value)
    {
        value=0;Span<byte> bytes=stackalloc byte[4];
        if(!Read(s,a,off,bytes))return false;
        value=BinaryPrimitives.ReadUInt32LittleEndian(bytes);return true;
    }
    private static bool Id(IHostQueueCopySource s,HostQueueCopyKind kind,ulong a,out HostLifetimeId id)
    {
        id=default;return a==0||Address(a)&&s.TryIdentity(kind,a,out id)&&id.Valid;
    }
    private static bool Drive(IHostQueueCopySource s,HostQueueCopyLayout l,ulong a,out HostQueuePayload p)
    {
        p=default;
        if(a==0)return true;
        if(!Id(s,HostQueueCopyKind.Payload,a,out var id)||!U32(s,a,l.Type,out uint type)||type!=0x33)return false;
        p=new(id,type);return true;
    }
    private static HostQueueCopyStatus Scan(IHostQueueCopySource s,HostQueueCopyLayout l,HostQueueCopyStamp stamp,
        Span<HostQueueRow> rows,out HostQueueHeader header)
    {
        header=default;
        if(!Id(s,HostQueueCopyKind.Owner,stamp.Owner,out var owner)||owner!=stamp.Key.Owner||
            !Ptr(s,stamp.Owner,l.List,out ulong list)||list==0||list==stamp.Owner||
            !Id(s,HostQueueCopyKind.List,list,out var listId)||listId!=stamp.Key.List)
            return HostQueueCopyStatus.Scope;
        if(!Ptr(s,stamp.Owner,l.Active,out ulong active)||!Ptr(s,list,l.Head,out ulong head)||
            !Ptr(s,list,l.Tail,out ulong tail)||!U32(s,list,l.Count,out uint count))return HostQueueCopyStatus.Read;
        if(count>HostQueueInventoryReference.MaxRows||count>rows.Length||
            (count==0?(head!=0||tail!=0):(head==0||tail==0)))return HostQueueCopyStatus.Inventory;
        var addresses=new HashSet<ulong>{stamp.Owner,list};
        var slots=new HashSet<long>{owner.Slot};
        if(!slots.Add(listId.Slot))return HostQueueCopyStatus.Inventory;
        if(active!=0&&!addresses.Add(active)||!Drive(s,l,active,out var activeId)||
            (active!=0&&!slots.Add(activeId.Id.Slot)))return HostQueueCopyStatus.Inventory;
        var wrappers=new HashSet<long>();var payloads=new HashSet<long>();
        if(active!=0)payloads.Add(activeId.Id.Generation);
        ulong prev=0,node=head;HostLifetimeId prevId=default,headId=default,tailId=default;
        for(int i=0;i<(int)count;i++)
        {
            if(node==0||!addresses.Add(node)||!Id(s,HostQueueCopyKind.Wrapper,node,out var w)||
                !slots.Add(w.Slot)||!wrappers.Add(w.Generation))return HostQueueCopyStatus.Inventory;
            if(!Ptr(s,node,l.Prev,out ulong back)||!Ptr(s,node,l.Next,out ulong next)||
                !Ptr(s,node,l.Payload,out ulong p))return HostQueueCopyStatus.Read;
            if(back!=prev||p==0||!addresses.Add(p)||!Drive(s,l,p,out var payload)||
                !slots.Add(payload.Id.Slot)||!payloads.Add(payload.Id.Generation)||
                !Id(s,HostQueueCopyKind.Wrapper,next,out var nextId))return HostQueueCopyStatus.Inventory;
            if(i>0&&rows[i-1].Next!=w)return HostQueueCopyStatus.Inventory;
            rows[i]=new(w,payload,prevId,nextId);
            if(i==0)headId=w;
            tailId=w;prev=node;prevId=w;node=next;
        }
        if(node!=0||prev!=tail||!s.TryStamp(out var end)||end!=stamp)return HostQueueCopyStatus.Changed;
        header=new(stamp.Key,(int)count,headId,tailId,activeId);return HostQueueCopyStatus.Observed;
    }

    // Mirrors the abort receiver's queue-head lookup. The caller owns
    // the synchronous host scope; readable memory alone does not attest life.
    [DllImport("kernel32.dll",ExactSpelling=true)]
    private static extern unsafe int ReadProcessMemory(nint process,nint address,byte* buffer,nuint size,out nuint read);
    private static unsafe bool CopyField<T>(nint address,int offset,out T value) where T:unmanaged
    {
        value=default;
        ulong a=unchecked((ulong)address);
        if(!Address(a)||offset<0||a>0x00007fffffffffffUL-(ulong)offset-(ulong)(sizeof(T)-1))return false;
        T copy=default;
        if(ReadProcessMemory((nint)(-1),(nint)(a+(ulong)offset),(byte*)&copy,(nuint)sizeof(T),out nuint read)==0||
            read!=(nuint)sizeof(T))return false;
        value=copy;return true;
    }
    private sealed unsafe class CurrentProcess : IHostFieldSource
    {
        internal static readonly CurrentProcess Instance=new();
        public bool TryCopy(ulong address,Span<byte> destination)
        {
            fixed(byte* p=destination)
                return ReadProcessMemory((nint)(-1),(nint)address,p,(nuint)destination.Length,out var n)!=0&&
                    n==(nuint)destination.Length;
        }
    }

    // 8193.37-17 RunActions removes the wrapper before dispatch. Only the
    // synchronous AI argument and active field participate here. No pointer
    // escapes, and repeat reads cannot certify allocation lifetime or ABA.
    internal static ActiveDriveStatus ObserveActive(nint actor,nint argument,HostQueueCopyLayout layout,
        int sequence,int remaining,int rebuild,out ActiveDriveSample sample)
    {
        sample=default;
        if(!OperatingSystem.IsWindows()||IntPtr.Size!=8||sequence!=0x50||remaining!=0x60||rebuild!=0x68)
            return ActiveDriveStatus.Invalid;
        return ObserveActive(CurrentProcess.Instance,(ulong)actor,(ulong)argument,layout,out sample);
    }

    internal static ActiveDriveStatus ObserveActive(IHostFieldSource source,ulong actor,ulong argument,
        HostQueueCopyLayout layout,out ActiveDriveSample sample)
    {
        sample=default;
        if(!layout.Valid||layout.Active!=0x240||layout.Type!=0||!Address(actor)||!Address(argument)||
            actor==argument)return ActiveDriveStatus.Invalid;
        Span<byte> pointer=stackalloc byte[8];
        Span<byte> fields=stackalloc byte[0x6c];
        ActiveDriveSample first=default;
        for(int pass=0;pass<2;pass++)
        {
            if(!Read(source,actor,layout.Active,pointer))return ActiveDriveStatus.ReadFailed;
            ulong active=BinaryPrimitives.ReadUInt64LittleEndian(pointer);
            if(active!=argument)return pass!=0?ActiveDriveStatus.Changed:
                active==0?ActiveDriveStatus.Missing:ActiveDriveStatus.Different;
            if(!Read(source,argument,0,fields))return ActiveDriveStatus.ReadFailed;
            if(BinaryPrimitives.ReadInt32LittleEndian(fields)!=0x33)return ActiveDriveStatus.WrongType;
            int seq=BinaryPrimitives.ReadInt32LittleEndian(fields[0x50..]);
            int count=BinaryPrimitives.ReadInt32LittleEndian(fields[0x60..]);
            if((uint)seq>255)return ActiveDriveStatus.BadSequence;
            if(count<0)return ActiveDriveStatus.BadRemaining;
            if(BinaryPrimitives.ReadInt32LittleEndian(fields[0x68..])!=0)return ActiveDriveStatus.Rebuilding;
            var current=new ActiveDriveSample(seq,count);
            if(pass!=0&&current!=first)return ActiveDriveStatus.Changed;
            first=current;
        }
        if(!Read(source,actor,layout.Active,pointer))return ActiveDriveStatus.ReadFailed;
        if(BinaryPrimitives.ReadUInt64LittleEndian(pointer)!=argument)return ActiveDriveStatus.Changed;
        sample=first;
        return ActiveDriveStatus.Observed;
    }

    internal static bool TryAbortHead(nint actor,HostQueueCopyLayout l,int sequence,int remaining,int rebuild,
        out ReleaseAbortHead head)
    {
        head=default;
        if(!OperatingSystem.IsWindows()||!l.Valid||sequence<0||sequence>156||remaining<0||remaining>156||
            rebuild<0||rebuild>156||!CopyField(actor,l.List,out nint list)||
            !CopyField(list,l.Head,out nint wrapper)||!CopyField(wrapper,l.Payload,out nint action)||
            !CopyField(action,l.Type,out int type)||type!=0x33||!CopyField(action,sequence,out int seq)||
            !CopyField(action,remaining,out int count)||!CopyField(action,rebuild,out int build))return false;
        var observed=new ReleaseAbortHead(list,wrapper,action,seq,count,build);
        // Repeat the address chain before publishing even a local snapshot.
        if(!observed.Valid||!CopyField(actor,l.List,out nint list2)||list2!=list||
            !CopyField(list,l.Head,out nint wrapper2)||wrapper2!=wrapper||
            !CopyField(wrapper,l.Payload,out nint action2)||action2!=action)return false;
        head=observed;return true;
    }

    // Two complete declared copies, not a lifetime or ABA proof. No partial
    // publication; no native source, hooks, or authority at this checkpoint.
    internal static HostQueueCopyStatus Capture(IHostQueueCopySource source,HostQueueCopyLayout layout,
        out HostQueueHeader header,out HostQueueRow[] rows)
    {
        header=default;rows=Array.Empty<HostQueueRow>();
        if(!layout.Valid)return HostQueueCopyStatus.Layout;
        try
        {
            if(!source.TryStamp(out var stamp)||!stamp.Valid)return HostQueueCopyStatus.Scope;
            Span<HostQueueRow> a=stackalloc HostQueueRow[HostQueueInventoryReference.MaxRows];
            Span<HostQueueRow> b=stackalloc HostQueueRow[HostQueueInventoryReference.MaxRows];
            var status=Scan(source,layout,stamp,a,out var first);
            if(status!=HostQueueCopyStatus.Observed)return status;
            status=Scan(source,layout,stamp,b,out var second);
            if(status!=HostQueueCopyStatus.Observed)return status;
            if(first!=second||!a[..first.Count].SequenceEqual(b[..second.Count]))return HostQueueCopyStatus.Changed;
            rows=a[..first.Count].ToArray();header=first;return HostQueueCopyStatus.Observed;
        }
        catch(Exception){return HostQueueCopyStatus.Fault;}
    }
}
#endif
