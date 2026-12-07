#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal static class ActorIdentityTable
{
    // 0 absent (and inserted if requested), 1 present, -1 budget/full.
    // Keys are full nonzero uint handles, not object or part slots.
    internal static int Probe(Span<uint> table,uint key,bool insert,ref int work,int budget)
    {
        if(key==0||table.Length!=512)return -1;
        int slot=(int)(unchecked(key*2654435761u)>>(32-9));
        for(int i=0;i<table.Length;i++)
        {
            if(work>=budget)return -1;
            work++;
            uint current=table[slot];
            if(current==key)return 1;
            if(current==0){if(insert)table[slot]=key;return 0;}
            slot=(slot+1)&511;
        }
        return -1;
    }
}

internal static class ActorEscapeProjection
{
    // Axis-aligned face projection. Use double arithmetic and require a
    // substantial strict interior margin; uncertain edge cases refuse.
    // This is a bounded numerical reference, not a native collision permit.
    internal static bool Interior(Vector3 p,in MotionTriangle t,int j,int k)
    {
        double Axis(Vector3 v,int i)=>i==0?v.X:i==1?v.Y:v.Z;
        double Side(Vector3 a,Vector3 b,Vector3 c)
        {
            double x=Axis(b,j)-Axis(a,j),y=Axis(b,k)-Axis(a,k);
            double u=Axis(c,j)-Axis(a,j),v=Axis(c,k)-Axis(a,k);
            return x*v-y*u;
        }
        double a=Side(t.A,t.B,p),b=Side(t.B,t.C,p),c=Side(t.C,t.A,p);
        const double margin=1e-5;
        return (a>margin&&b>margin&&c>margin)||(a<-margin&&b<-margin&&c<-margin);
    }
}
#endif
