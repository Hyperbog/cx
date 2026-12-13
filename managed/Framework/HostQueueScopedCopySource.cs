#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CX.Services.WorldCollision;

namespace CX.Framework;

// Cold current-process copy source. Explicit lifetime declarations only;
// no native hook calls this yet. A readable page is NOT a live object.
internal sealed unsafe class HostQueueScopedCopySource : IHostQueueCopySource
{
    [DllImport("kernel32.dll",ExactSpelling=true)]
    private static extern int ReadProcessMemory(nint process,nint address,byte* buffer,nuint size,out nuint read);

    private readonly record struct Entry(HostQueueCopyKind Kind,ulong Address,int Size,HostLifetimeId Id,bool Live);
    private const ulong MaxAddress=0x00007fffffffffffUL;
    internal const int MaxBirths=128,MaxMutations=128;
    private readonly object _gate=new();
    private readonly List<Entry> _history=new();
    private readonly HostQueueKey _key;
    private readonly ulong _owner;
    private long _mutation,_generation;
    private bool _busy;
    private RetirementFault _fault;
    internal RetirementFault Fault { get { lock(_gate)return _fault; } }
    internal bool NativeAuthority=>false;
    internal HostQueueKey Key=>_key;

    private static int Size(HostQueueCopyKind kind)=>kind switch
    {
        HostQueueCopyKind.Owner=>0x248,HostQueueCopyKind.List=>24,
        HostQueueCopyKind.Wrapper=>24,HostQueueCopyKind.Payload=>160,_=>0
    };
    private static bool Range(ulong address,int size)=>size>0&&address>=0x10000&&
        (address&7)==0&&address<=MaxAddress-(ulong)(size-1);
    private bool Fail(RetirementFault fault){if(_fault==0)_fault=fault;return false;}
    private bool OnThread()
    {
        if(_fault!=0)return false;
        return Environment.CurrentManagedThreadId==_key.Scope.HostThread||Fail(RetirementFault.Scope);
    }
    // Owner/list declarations are supplied only by a trusted lifetime producer.
    // Tests own the allocations; a future adapter must attest the same scope.
    internal HostQueueScopedCopySource(RetirementScope scope,ulong owner,ulong list)
    {
        _owner=owner;
        if(!OperatingSystem.IsWindows()||!Environment.Is64BitProcess||!scope.Valid||
            scope.HostThread!=Environment.CurrentManagedThreadId)
        { _fault=RetirementFault.Scope;return; }
        if(!BirthCore(HostQueueCopyKind.Owner,owner,out var ownerId)||
            !BirthCore(HostQueueCopyKind.List,list,out var listId))return;
        _key=new(scope,ownerId,listId);
    }
    private bool BirthCore(HostQueueCopyKind kind,ulong address,out HostLifetimeId id)
    {
        id=default;int size=Size(kind);
        if(!Range(address,size))return Fail(RetirementFault.Scope);
        if(_history.Count>=MaxBirths)return Fail(RetirementFault.Budget);
        long slot=0;
        foreach(var e in _history)
        {
            if(e.Address==address)slot=e.Id.Slot;
            if(e.Live&&address<e.Address+(ulong)e.Size&&e.Address<address+(ulong)size)
                return Fail(RetirementFault.Sequence);
        }
        long gen=++_generation;id=new(gen,slot==0?gen:slot);
        _history.Add(new(kind,address,size,id,true));return true;
    }
    internal long Begin()
    {
        lock(_gate)
        {
            if(!OnThread())return 0;
            if(_busy){Fail(RetirementFault.Sequence);return 0;}
            if(_mutation>=MaxMutations){Fail(RetirementFault.Budget);return 0;}
            _busy=true;return ++_mutation;
        }
    }
    internal bool Birth(long token,HostQueueCopyKind kind,ulong address,out HostLifetimeId id)
    {
        lock(_gate)
        {
            id=default;
            if(!OnThread())return false;
            if(!_busy||token!=_mutation||kind is not (HostQueueCopyKind.Wrapper or HostQueueCopyKind.Payload))
                return Fail(RetirementFault.Sequence);
            return BirthCore(kind,address,out id);
        }
    }
    // Must be a declared completed destruction, not a pop, absence or AI return.
    internal bool Death(long token,HostQueueCopyKind kind,ulong address,HostLifetimeId id)
    {
        lock(_gate)
        {
            if(!OnThread())return false;
            if(!_busy||token!=_mutation||kind is not (HostQueueCopyKind.Wrapper or HostQueueCopyKind.Payload))
                return Fail(RetirementFault.Sequence);
            for(int i=0;i<_history.Count;i++)
            {
                var e=_history[i];
                if(e.Live&&e.Kind==kind&&e.Address==address&&e.Id==id)
                {_history[i]=e with { Live=false };return true;}
            }
            return Fail(RetirementFault.Sequence);
        }
    }
    internal bool End(long token)
    {
        lock(_gate)
        {
            if(!OnThread())return false;
            if(!_busy||token!=_mutation)return Fail(RetirementFault.Sequence);
            _busy=false;return true;
        }
    }
    internal void Lose(){lock(_gate)Fail(RetirementFault.Lost);}
    internal void Revoke(){lock(_gate)Fail(RetirementFault.Revoked);}
    public bool TryStamp(out HostQueueCopyStamp stamp)
    {
        lock(_gate)
        {
            stamp=default;
            if(!OnThread()||_busy)return false;
            stamp=new(_key,_key.Scope.HostThread,_owner,_mutation,false);return stamp.Valid;
        }
    }
    public bool TryIdentity(HostQueueCopyKind kind,ulong address,out HostLifetimeId id)
    {
        lock(_gate)
        {
            id=default;if(!OnThread()||_busy)return false;
            foreach(var e in _history)if(e.Live&&e.Kind==kind&&e.Address==address){id=e.Id;return true;}
            return Fail(RetirementFault.Sequence);
        }
    }
    public bool TryCopy(ulong address,Span<byte> destination)
    {
        lock(_gate)
        {
            destination.Clear();
            if(!OnThread()||_busy)return false;
            if(destination.Length is not (4 or 8)||address>MaxAddress-(ulong)(destination.Length-1))
                return Fail(RetirementFault.Scope);
            bool covered=false;
            foreach(var e in _history)
                if(e.Live&&address>=e.Address&&address-e.Address<=(ulong)(e.Size-destination.Length))
                {covered=true;break;}
            if(!covered)return Fail(RetirementFault.Scope);
            // Win32 BOOL is 32 bits; SIZE_T is pointer-sized. Current-process
            // pseudo handle only, no external process access or memory writes.
            fixed(byte* dst=destination)
            {
                if(ReadProcessMemory((nint)(-1),(nint)address,dst,(nuint)destination.Length,out nuint read)!=0&&
                    read==(nuint)destination.Length)return true;
            }
            destination.Clear();return Fail(RetirementFault.Lost);
        }
    }
}
#endif
