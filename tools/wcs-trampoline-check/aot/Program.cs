using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static unsafe class Program
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Sample { internal nint Last; internal uint Calls; }
    [DllImport("funchook",ExactSpelling=true)] private static extern nint funchook_create();
    [DllImport("funchook",ExactSpelling=true)] private static extern int funchook_prepare(nint fh,ref nint target,nint hook);
    [DllImport("funchook",ExactSpelling=true)] private static extern int funchook_install(nint fh,int flags);
    [DllImport("funchook",ExactSpelling=true)] private static extern int funchook_uninstall(nint fh,int flags);
    [DllImport("funchook",ExactSpelling=true)] private static extern int funchook_destroy(nint fh);
    [DllImport("controlled",ExactSpelling=true)] private static extern nint controlled_target();
    [DllImport("controlled",ExactSpelling=true)] private static extern nint controlled_invoke(Sample* sample,nint payload);
    [DllImport("controlled",ExactSpelling=true)] private static extern int controlled_worker(Sample* sample,nint payload,out nint result,out uint tid);
    [DllImport("kernel32.dll",ExactSpelling=true)] private static extern uint GetCurrentThreadId();

    private static delegate* unmanaged<nint,nint,nint> _original;
    private static int _calls,_beforeFaults,_afterFaults,_mode,_assertions;
    private static nint _seenSample,_seenPayload;
    private static uint _thread;
    private static void Expect(bool ok,string why)
    {
        ++_assertions;
        if(!ok)throw new InvalidOperationException("EFP_AOT_TRAMPOLINE_FAIL: "+why);
    }
    [UnmanagedCallersOnly]
    private static nint Observe(nint sample,nint payload)
    {
        // Observer failures must not swallow or replay the original call.
        try
        {
            _calls++;_seenSample=sample;_seenPayload=payload;_thread=GetCurrentThreadId();
            if(_mode==1)throw new InvalidOperationException("controlled pre-observer failure");
        }
        catch(Exception){_beforeFaults++;}
        nint result=_original(sample,payload);
        try
        {
            if(_mode==2)throw new InvalidOperationException("controlled post-observer failure");
        }
        catch(Exception){_afterFaults++;}
        return result;
    }
    private static int Main()
    {
        Expect(OperatingSystem.IsWindows()&&Environment.Is64BitProcess&&!RuntimeFeature.IsDynamicCodeSupported,"Windows x64 NativeAOT required");
        nint target=controlled_target();
        byte[] expected=[0x48,0x89,0x5c,0x24,0x10,0x57,0x48,0x83,0xec,0x20];
        ReadOnlySpan<byte> entry=new((void*)target,expected.Length);
        Expect(entry.SequenceEqual(expected),"exact synthetic prologue");
        Sample a=default,b=default,c=default;
        long p=0x1122334455667788L,q=0x123456789abcdefL;
        nint pp=(nint)(&p),qp=(nint)(&q);
        Expect(controlled_invoke(&a,pp)==(nint)(&a)&&a.Calls==1&&a.Last==pp&&_calls==0,"native baseline");
        nint fh=funchook_create();
        Expect(fh!=0,"create");
        nint tramp=target;
        Expect(funchook_prepare(fh,ref tramp,(nint)(delegate* unmanaged<nint,nint,nint>)&Observe)==0,"prepare managed callback");
        Expect(tramp!=0&&tramp!=target&&entry.SequenceEqual(expected),"separate trampoline and unchanged entry");
        _original=(delegate* unmanaged<nint,nint,nint>)tramp;
        Expect(funchook_install(fh,0)==0&&!entry.SequenceEqual(expected),"install patches entry");
        uint mainThread=GetCurrentThreadId();
        Expect(controlled_invoke(&a,qp)==(nint)(&a)&&a.Calls==2&&a.Last==qp&&_calls==1&&
            _seenSample==(nint)(&a)&&_seenPayload==qp&&_thread==mainThread,"native to AOT to original");
        Expect(controlled_invoke(&a,0)==0&&a.Calls==3&&a.Last==0&&_calls==2&&_seenPayload==0,"null forwarded");
        _mode=1;
        Expect(controlled_invoke(&b,pp)==(nint)(&b)&&b.Calls==1&&b.Last==pp&&_calls==3&&_beforeFaults==1,"pre-observer exception contained");
        _mode=2;
        Expect(controlled_invoke(&b,qp)==(nint)(&b)&&b.Calls==2&&b.Last==qp&&_calls==4&&_afterFaults==1,"post-observer exception contained");
        _mode=0;
        Expect(controlled_worker(&c,pp,out nint result,out uint tid)==1&&result==(nint)(&c)&&c.Calls==1&&c.Last==pp&&
            _calls==5&&tid!=0&&tid!=mainThread&&_thread==tid&&_seenSample==(nint)(&c)&&_seenPayload==pp,"native-created thread callback and exact forwarding");
        Expect(_original((nint)(&c),qp)==(nint)(&c)&&c.Calls==2&&c.Last==qp&&_calls==5,"direct original bypass");
        Expect(funchook_uninstall(fh,0)==0&&entry.SequenceEqual(expected),"uninstall restores entry");
        Expect(controlled_invoke(&c,pp)==(nint)(&c)&&c.Calls==3&&c.Last==pp&&_calls==5,"restored native invocation");
        Expect(funchook_destroy(fh)==0,"destroy");
        _original=null;
        Console.WriteLine($"EFP_NATIVEAOT_TRAMPOLINE_PASS ({_assertions} assertions, native caller and native thread, contained observer faults, no game authority)");
        return 0;
    }
}
