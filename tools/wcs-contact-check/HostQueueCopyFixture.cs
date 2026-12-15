using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using CX.Framework;
using CX.Services.WorldCollision;

internal static class HostQueueCopyFixture
{
    private sealed class Memory : IHostQueueCopySource
    {
        internal readonly Dictionary<ulong,byte> Bytes=new();
        internal readonly Dictionary<(HostQueueCopyKind,ulong),HostLifetimeId> Ids=new();
        internal HostQueueCopyStamp Stamp;
        internal int Reads,FailAt,ChangeAt,HeaderChangeAt,ClearAt,SequenceAt;
        public bool TryStamp(out HostQueueCopyStamp stamp){stamp=Stamp;return true;}
        public bool TryIdentity(HostQueueCopyKind kind,ulong address,out HostLifetimeId id)=>Ids.TryGetValue((kind,address),out id);
        public bool TryCopy(ulong address,Span<byte> destination)
        {
            Reads++;
            if(Reads==ClearAt)Put(0x10240,0);
            if(Reads==SequenceAt)Put(0x15050,2,4);
            if(Reads==ChangeAt)Stamp=Stamp with { Mutation=Stamp.Mutation+1 };
            if(Reads==HeaderChangeAt)Put(0x10000+0x240,0x15000);
            if(Reads==FailAt)return false;
            for(int i=0;i<destination.Length;i++)if(!Bytes.TryGetValue(address+(ulong)i,out destination[i]))return false;
            return true;
        }
        internal void Put(ulong address,ulong value,int width=8)
        {
            Span<byte> b=stackalloc byte[8];BinaryPrimitives.WriteUInt64LittleEndian(b,value);
            for(int i=0;i<width;i++)Bytes[address+(ulong)i]=b[i];
        }
    }
    internal static void Check()
    {
        int n=0;void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Host queue copy: "+why);}
        var layout=new HostQueueCopyLayout(0x100,0x240,0,8,0x10,0,8,0x10,0);
        var key=new HostQueueKey(new(1,2,3,4,5,6,7),new(1,900),new(1,901));
        Memory m=new();
        void Reset()
        {
            m=new(){Stamp=new(key,7,0x10000,0,false)};
            m.Ids[(HostQueueCopyKind.Owner,0x10000)]=key.Owner;
            m.Ids[(HostQueueCopyKind.List,0x11000)]=key.List;
            m.Ids[(HostQueueCopyKind.Wrapper,0x12000)]=new(1,902);
            m.Ids[(HostQueueCopyKind.Payload,0x13000)]=new(1,903);
            m.Ids[(HostQueueCopyKind.Payload,0x15000)]=new(2,904);
            m.Put(0x10100,0x11000);m.Put(0x10240,0);
            m.Put(0x11000,0x12000);m.Put(0x11008,0x12000);m.Put(0x11010,1,4);
            m.Put(0x12000,0);m.Put(0x12008,0);m.Put(0x12010,0x13000);
            m.Put(0x13000,0x33,4);m.Put(0x15000,0x33,4);
        }
        HostQueueCopyStatus Capture()=>HostQueueCopyReader.Capture(m,layout,out _,out _);
        void Reject(string why)
        {
            var result=HostQueueCopyReader.Capture(m,layout,out var h,out var r);
            Expect(result!=HostQueueCopyStatus.Observed&&h==default&&r.Length==0,why);
        }
        Reset();Expect(HostQueueCopyReader.Capture(m,layout,out var h,out var rows)==HostQueueCopyStatus.Observed&&
            h.Count==1&&rows.Length==1&&rows[0].Payload.Id.Slot==903&&m.Reads==18,"complete double copy with supplied generations");
        Reset();m.Put(0x10240,0x15000);Expect(Capture()==HostQueueCopyStatus.Observed,"separate active");
        Reset();m.Put(0x11000,0);m.Put(0x11008,0);m.Put(0x11010,0,4);Expect(Capture()==HostQueueCopyStatus.Observed,"empty inventory");
        Reset();m.Put(0x11010,uint.MaxValue,4);Reject("unsigned cap before traversal");
        Reset();m.Put(0x12008,0x12000);Reject("cycle");
        Reset();m.Put(0x12000,0x12000);Reject("bad prev");
        Reset();m.Put(0x13000,1,4);Reject("mixed type");
        Reset();m.Put(0x10240,0x13000);Reject("active alias");
        Reset();m.Ids.Remove((HostQueueCopyKind.Payload,0x13000));Reject("unknown generation");
        Reset();m.FailAt=7;Reject("failed read");
        Reset();m.ChangeAt=8;Reject("mutation during copy");
        Reset();m.HeaderChangeAt=10;Reject("same stamp changed active");
        Reset();m.Stamp=m.Stamp with { Busy=true };Reject("busy");
        Reset();m.Stamp=m.Stamp with { Thread=6 };Reject("foreign thread");
        Reset();m.Stamp=m.Stamp with { Owner=ulong.MaxValue-7 };Reject("invalid address");
        Reset();Expect(HostQueueCopyReader.Capture(m,layout with { Count=0 },out _,out _)==HostQueueCopyStatus.Layout,"overlap layout");
        void Executing()
        {
            Reset();
            m.Put(0x10240,0x15000);
            for(ulong offset=4;offset<0x6c;offset+=4)m.Put(0x15000+offset,0,4);
            m.Put(0x15050,255,4);
            m.Put(0x15060,1,4);
        }
        void Observe(ActiveDriveStatus expected,string why,ulong argument=0x15000)
        {
            var status=HostQueueCopyReader.ObserveActive(m,0x10000,argument,layout,out var sample);
            Expect(status==expected&&sample==(status==ActiveDriveStatus.Observed?
                new ActiveDriveSample(255,1):default),why);
        }
        Executing();Observe(ActiveDriveStatus.Observed,"unrelated pending drive");
        m.Put(0x10100,0);Observe(ActiveDriveStatus.Observed,"no queue read");
        Executing();m.Put(0x11000,0);m.Put(0x11008,0);m.Put(0x11010,0,4);
        Observe(ActiveDriveStatus.Observed,"last queued action detached");
        Executing();Observe(ActiveDriveStatus.Different,"pending argument rejected",0x13000);
        Expect(m.Reads==1,"do not inspect mismatched payload");
        Executing();m.Put(0x10240,0);Observe(ActiveDriveStatus.Missing,"active cleared");
        Executing();m.Put(0x15000,1,4);Observe(ActiveDriveStatus.WrongType,"not drive");
        Executing();m.Put(0x15050,256,4);Observe(ActiveDriveStatus.BadSequence,"invalid wire sequence");
        Executing();m.Put(0x15060,uint.MaxValue,4);Observe(ActiveDriveStatus.BadRemaining,"negative count");
        Executing();m.Put(0x15068,1,4);Observe(ActiveDriveStatus.Rebuilding,"rebuild still pending");
        Executing();m.ClearAt=5;Observe(ActiveDriveStatus.Changed,"clear after second copy");
        Executing();m.SequenceAt=4;Observe(ActiveDriveStatus.Changed,"changed fields");
        for(int read=1;read<=5;read++)
        {
            Executing();m.FailAt=read;Observe(ActiveDriveStatus.ReadFailed,"partial copy");
        }
        Console.WriteLine($"EFP_HOST_QUEUE_COPY_PASS ({n} assertions, injected bytes only, no native authority)");
    }
}
