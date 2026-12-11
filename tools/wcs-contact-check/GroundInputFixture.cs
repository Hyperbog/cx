using System;
using System.Numerics;
using CX.Services.Camera;

internal static class GroundInputFixture
{
    private readonly record struct VerdictProbe(GroundProbe Full,GroundProbe Forward,GroundProbe Side):GroundInputPolicy.IProbe
    {
        public GroundProbe Probe(float f,float s)=>f!=0&&s!=0?Full:f!=0?Forward:Side;
    }
    private readonly record struct Wall(Vector2 Inward,bool Corner=false):GroundInputPolicy.IProbe
    {
        public GroundProbe Probe(float f,float s)=>Vector2.Dot(new(f,s),Inward)>0||(Corner&&s>0)
            ?GroundProbe.Blocked:GroundProbe.Clear;
    }
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Ground input: "+why);}
        // Distinct outer and inner addresses model the real wrapper chain.
        nint outer=0x1000,inner=0x2000,replacement=0x3000;
        Expect(GroundInputPolicy.DriveContextMatches(inner,inner,inner),"live internal hook identity");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,outer),"outer pointer is not the internal client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,replacement),"replaced internal client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,outer,inner),"wrong captured client");
        Expect(!GroundInputPolicy.DriveContextMatches(inner,inner,0),"missing current client");
        Expect(!GroundInputPolicy.DriveContextMatches(0,0,0),"null identity");
        Console.WriteLine("EFP_DRIVE_CONTEXT_IDENTITY_SELFCHECK_PASS (internal callback identity, distinct outer wrapper, replacement and null refusal)");
        var clear=GroundProbe.Clear;var blocked=GroundProbe.Blocked;var unknown=GroundProbe.Unknown;
        foreach(var a in new[]{-1,0,1,2})
        foreach(var b in new[]{-1,0,1,2})
            Expect(GroundInputPolicy.Combine(a,b)==(a is not(0 or 1)||b is not(0 or 1)?unknown:
                a==1&&b==1?clear:blocked),"native result matrix");
        var wall=new Wall(Vector2.UnitX);
        var stop=GroundInputPolicy.Select(1,0,wall);
        Expect(stop==new GroundInputChoice(0,0,GroundInputKind.Stopped),"head-on stop");
        for(int i=0;i<100;i++)
        {
            Expect(GroundInputPolicy.Select(1,0,wall)==stop,"repeat stable stop");
            Expect(GroundInputPolicy.Select(1,1,wall)==new GroundInputChoice(0,1,GroundInputKind.Axis),"requested tangent");
            Expect(GroundInputPolicy.Select(-1,0,wall)==new GroundInputChoice(-1,0,GroundInputKind.Requested),"retreat without latch");
        }
        Expect(GroundInputPolicy.Select(1,1,new Wall(Vector2.UnitX,true)).Kind==GroundInputKind.Stopped,"corner");
        Expect(GroundInputPolicy.Select(1,1,new VerdictProbe(unknown,clear,clear)).Kind==GroundInputKind.NativeFallback,"unknown full");
        Expect(GroundInputPolicy.Select(1,1,new VerdictProbe(blocked,blocked,unknown)).Kind==GroundInputKind.NativeFallback,"unknown axis");
        Expect(GroundInputPolicy.Select(1,-1,new VerdictProbe(blocked,blocked,clear))==new GroundInputChoice(0,-1,GroundInputKind.Axis),"negative requested axis");
        Expect(GroundInputPolicy.Select(-1,-1,new VerdictProbe(clear,blocked,blocked)).Kind==GroundInputKind.Requested,"clear full preferred");
        Expect(GroundInputPolicy.Select(float.NaN,1,wall).Kind==GroundInputKind.NativeFallback,"invalid input");
        Expect(GroundInputPolicy.ValidOrigins(Vector3.Zero,new(.01f,0,0))&&!GroundInputPolicy.ValidOrigins(Vector3.Zero,new(.03f,0,0)),"dual root gate");
        Expect(!GroundInputPolicy.ValidOrigins(new(float.NaN),Vector3.Zero),"invalid origin");
        Expect(GroundInputPolicy.OwnsDrain(true,100,100)&&GroundInputPolicy.OwnsDrain(true,100,1600)&&
            !GroundInputPolicy.OwnsDrain(true,100,1601)&&!GroundInputPolicy.OwnsDrain(true,100,99),"bounded stop drain");
        Console.WriteLine($"EFP_GROUND_INPUT_POLICY_SELFCHECK_PASS ({n} assertions, exact requested axes, native fallback, no recovery latch)");
    }
}
