using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Framework;
using CX.Services.WorldCollision;

internal static class HostQueueScopedCopyFixture
{
    [DllImport("kernel32.dll",ExactSpelling=true)]
    private static extern nint VirtualAlloc(nint address,nuint size,uint allocation,uint protection);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    private static extern int VirtualFree(nint address,nuint size,uint freeType);

    internal static void Check()
    {
        if(!OperatingSystem.IsWindows()||!Environment.Is64BitProcess)
        {Console.WriteLine("EFP_HOST_QUEUE_SCOPED_COPY_SKIP (requires Windows x64)");return;}
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Scoped host copy: "+why);}
        int thread=Environment.CurrentManagedThreadId;
        var scope=new RetirementScope(1,2,3,4,5,thread,thread);
        var layout=new HostQueueCopyLayout(0x100,0x240,0,8,0x10,0,8,0x10,0);
        var owner=new byte[0x248];var list=new byte[24];var wrapper=new byte[24];var payload=new byte[160];
        var pins=new GCHandle[4];
        try
        {
            byte[][] buffers=[owner,list,wrapper,payload];
            for(int i=0;i<4;i++)pins[i]=GCHandle.Alloc(buffers[i],GCHandleType.Pinned);
            ulong o=(ulong)pins[0].AddrOfPinnedObject(),l=(ulong)pins[1].AddrOfPinnedObject(),
                w=(ulong)pins[2].AddrOfPinnedObject(),p=(ulong)pins[3].AddrOfPinnedObject();
            BinaryPrimitives.WriteUInt64LittleEndian(owner.AsSpan(0x100),l);
            BinaryPrimitives.WriteUInt64LittleEndian(list,w);
            BinaryPrimitives.WriteUInt64LittleEndian(list.AsSpan(8),w);
            BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(16),1);
            BinaryPrimitives.WriteUInt64LittleEndian(wrapper.AsSpan(16),p);
            BinaryPrimitives.WriteUInt32LittleEndian(payload,0x33);
            HostQueueScopedCopySource s=new(scope,o,l);
            HostLifetimeId wi=default,pi=default;
            void Start()
            {
                s=new(scope,o,l);long token=s.Begin();
                Expect(token>0,"mutation begin");
                Expect(!s.TryStamp(out _),"busy source refuses publication");
                Expect(s.Birth(token,HostQueueCopyKind.Wrapper,w,out wi),"wrapper birth");
                Expect(s.Birth(token,HostQueueCopyKind.Payload,p,out pi),"payload birth");
                Expect(s.End(token),"mutation end");
            }
            Start();
            Expect(HostQueueCopyReader.Capture(s,layout,out var header,out var rows)==HostQueueCopyStatus.Observed&&
                header.Count==1&&rows[0].Wrapper==wi&&rows[0].Payload.Id==pi&&!s.NativeAuthority,"actual current-process copied bytes");
            long t=s.Begin();Expect(s.Death(t,HostQueueCopyKind.Wrapper,w,wi),"declared wrapper death");
            Expect(s.Birth(t,HostQueueCopyKind.Wrapper,w,out var fresh)&&fresh.Generation>wi.Generation&&fresh.Slot==wi.Slot,"same slot new generation");
            Expect(s.End(t)&&s.TryIdentity(HostQueueCopyKind.Payload,p,out var unchanged)&&unchanged==pi,"payload unchanged");
            Expect(HostQueueCopyReader.Capture(s,layout,out _,out rows)==HostQueueCopyStatus.Observed&&rows[0].Wrapper==fresh,"fresh identity copied");
            t=s.Begin();Expect(!s.Death(t,HostQueueCopyKind.Wrapper,w,wi)&&s.Fault==RetirementFault.Sequence,"stale free refused");
            Start();t=s.Begin();Expect(!s.Birth(t,HostQueueCopyKind.Payload,p,out _)&&s.Fault==RetirementFault.Sequence,"live alias refused");
            Start();Span<byte> bytes=stackalloc byte[8];
            Expect(!s.TryCopy(1,bytes)&&s.Fault==RetirementFault.Scope,"unregistered address refused");
            Start();Expect(!s.TryCopy(o+0x244,bytes),"range straddle refused");
            Start();bool foreign=true;var other=new Thread(()=>foreign=s.TryStamp(out _));other.Start();other.Join();
            Expect(!foreign&&s.Fault==RetirementFault.Scope,"actual foreign thread invalidates");
            Start();s.Revoke();Expect(!s.TryStamp(out _)&&s.Fault==RetirementFault.Revoked,"revocation sticky");
            Start();t=s.Begin();Expect(!s.End(t+1)&&s.Fault==RetirementFault.Sequence,"wrong token");
            Start();t=s.Begin();Expect(s.Begin()==0&&s.Fault==RetirementFault.Sequence,"nested writer");
            // Controlled insertion at the same call-local boundary.
            list.AsSpan().Clear();
            var probe=HostQueueInsertionProbe.Open(scope,layout,o,l,p);
            Expect(probe!=null,"empty insertion probe opens");
            BinaryPrimitives.WriteUInt64LittleEndian(list,w);
            BinaryPrimitives.WriteUInt64LittleEndian(list.AsSpan(8),w);
            BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(16),1);
            Expect(probe!.Complete(w)&&!probe.Complete(w),"one matching insertion, no reuse");
            Expect(HostQueueInsertionProbe.Open(scope,layout,o,l,p)==null,"nonempty queue refuses");
            list.AsSpan().Clear();
            probe=HostQueueInsertionProbe.Open(scope,layout,o,l,p);
            Expect(probe!=null&&!probe.Complete(0),"missing wrapper refuses");
            list.AsSpan().Clear();
            probe=HostQueueInsertionProbe.Open(scope,layout,o,l,p);
            Expect(probe!=null,"second empty probe");
            probe!.Close();Expect(!probe.Complete(w),"closed probe cannot publish");
            nint inaccessible=VirtualAlloc(0,4096,0x2000,0x01); // reserve only, not committed
            Expect(inaccessible!=0,"reserve unreadable test page");
            try
            {
                s=new(scope,o,l);t=s.Begin();
                Expect(s.Birth(t,HostQueueCopyKind.Payload,(ulong)inaccessible,out _)&&s.End(t),"declared unreadable region");
                bytes.Fill(0xff);
                Expect(!s.TryCopy((ulong)inaccessible,bytes)&&s.Fault==RetirementFault.Lost&&
                    BinaryPrimitives.ReadUInt64LittleEndian(bytes)==0,"OS copy failure clears result");
            }
            finally{Expect(VirtualFree(inaccessible,0,0x8000)!=0,"release reserved page");}
        }
        finally{foreach(var pin in pins)if(pin.IsAllocated)pin.Free();}
        Console.WriteLine($"EFP_HOST_QUEUE_SCOPED_COPY_PASS ({n} assertions, Windows current-process controlled allocations, no native authority)");
    }
}
