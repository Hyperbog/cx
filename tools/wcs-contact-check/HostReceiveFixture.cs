using System;
using CX.Services.WorldCollision;

internal static class HostReceiveFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string label){n++;if(!ok)throw new InvalidOperationException("Host receive: "+label);}
        HostReceiveObservation s=default;
        Expect(!s.EnterAction(1,1),"outside receive");
        s=new(){Serial=1,Epoch=2,Actor=3};
        Expect(!s.EnterAction(4,2)&&s.Calls==0,"other actor");
        Expect(!s.EnterAction(3,3)&&s.Calls==0,"controller mutation");
        Expect(!s.EnterAction(3,0)&&s.Calls==0,"unstable epoch");
        Expect(s.EnterAction(3,2)&&s.Calls==1,"scoped construction");
        var outer=s;s=default;
        Expect(!s.EnterAction(3,2),"nested unassociated");
        s=outer;
        Expect(s.EnterAction(3,2)&&s.Calls==2,"multiple calls distinct");
        s.Calls=int.MaxValue;
        Expect(!s.EnterAction(3,2)&&s.Calls==int.MaxValue,"saturation");
        for(int current=0;current<256;current++)
        {
            Expect(HostReceiveObservation.ClientSequenceGate(true,0,(byte)current),"zero bypass");
            Expect(HostReceiveObservation.ClientSequenceGate(true,current,(byte)current),"equal");
            int other=current==255?1:current+1;
            Expect(!HostReceiveObservation.ClientSequenceGate(true,other,(byte)current),"nonzero mismatch");
            Expect(HostReceiveObservation.ClientSequenceGate(false,other,(byte)current),"not driving");
        }
        Expect(!HostReceiveObservation.ClientSequenceGate(true,-1,0),"invalid negative");
        Expect(!HostReceiveObservation.ClientSequenceGate(false,256,0),"invalid large");
        Console.WriteLine($"EFP_HOST_RECEIVE_SELFCHECK_PASS ({n} assertions, scoped construction and sequence gate, no authorization)");
    }
}
