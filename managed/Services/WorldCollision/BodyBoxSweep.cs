#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// The outward CPU vertex interval is retained, not reconstructed from
// the circumscribed sphere. A direct body is an ownership role, not an
// anatomical or equipment-slot attestation.
internal readonly record struct SampleBodyBox(Vector3 Lo,Vector3 Hi,bool Valid)
{
    internal bool Supported=>Valid&&Point(Lo)&&Point(Hi)&&Lo.X<=Hi.X&&Lo.Y<=Hi.Y&&Lo.Z<=Hi.Z;
    internal static bool Point(Vector3 v)=>FiniteWallFace.Finite(v)&&
        Math.Abs(v.X)<=CameraRegionalSweep.CoordinateLimit&&
        Math.Abs(v.Y)<=CameraRegionalSweep.CoordinateLimit&&Math.Abs(v.Z)<=CameraRegionalSweep.CoordinateLimit;
    internal bool Matches(ActorPartEnvelope s)=>Supported&&
        ActorClearanceReference.Envelope(s.Object,s.Part,s.Role,Lo,Hi,out var derived)&&derived==s;
}
internal readonly record struct BodyBoxResult(bool Complete,int Parts,int Initial,int Impact,int SphereOnly);

// Constant-shape translated AABB versus finite triangle. Intersect the
// time intervals of the 13 separating axes: 3 box axes, triangle normal,
// and 9 edge cross axes. All axes use the SAME time parameter. This is
// tighter than a sphere or the AABB of the entire swept volume.
// Counterfactual CPU sample only: not a native route or mesh contact proof.
internal static class BodyBoxSweep
{
    internal const int AxisWork=13;
    // Absolute projection slack after max-component normalization, in
    // the restricted world domain. Retain near-contact and near-parallel
    // uncertainty; no exact arithmetic or GPU equivalence is claimed.
    private const double Slack=1e-6;
    private readonly record struct D(double X,double Y,double Z)
    {
        internal D(Vector3 v):this(v.X,v.Y,v.Z){}
        public static D operator -(D a,D b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static D operator /(D a,double b)=>new(a.X/b,a.Y/b,a.Z/b);
        internal double Dot(D b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal D Cross(D b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        internal double Max=>Math.Max(Math.Abs(X),Math.Max(Math.Abs(Y),Math.Abs(Z)));
    }
    internal static EnvelopeContact Classify(NativeRootChord c,SampleBodyBox box,in MotionTriangle t)
    {
        if(!box.Supported||!c.Supported||
            !SampleBodyBox.Point(c.Start)||!SampleBodyBox.Point(c.End)||
            !CameraRegionalSweep.Supported(t))return EnvelopeContact.Invalid;
        D a=new(t.A),b=new(t.B),d=new(t.C),lo=new(box.Lo),hi=new(box.Hi);
        D shift=new D(c.Start)-new D(c.End);
        D x=new(1,0,0),y=new(0,1,0),z=new(0,0,1);
        double enter=0,exit=1;bool initial=true,coordinate=true,refine=false;
        // A linear inequality g(t)<=Slack, using the gaps at both ends.
        bool Clip(double g0,double g1)
        {
            if(g0>Slack)initial=false;
            if(g0>Slack&&g1>Slack)return false;
            if(g0>Slack)
            {
                // Near-parallel constraints do not claim a separating time.
                if(g0-g1>Slack)enter=Math.Max(enter,Math.BitDecrement((g0-Slack)/(g0-g1)));
                else if(coordinate)refine=true;
            }
            else if(g1>Slack)
            {
                if(g1-g0>Slack)exit=Math.Min(exit,Math.BitIncrement((Slack-g0)/(g1-g0)));
                else if(coordinate)refine=true;
            }
            return enter<=exit;
        }
        bool Axis(D v)
        {
            double m=v.Max;if(m==0)return true;
            v=v/m;
            double p=a.Dot(v),q=b.Dot(v),r=d.Dot(v);
            double tLo=Math.Min(p,Math.Min(q,r)),tHi=Math.Max(p,Math.Max(q,r));
            D lower=new(v.X>=0?lo.X:hi.X,v.Y>=0?lo.Y:hi.Y,v.Z>=0?lo.Z:hi.Z);
            D upper=new(v.X>=0?hi.X:lo.X,v.Y>=0?hi.Y:lo.Y,v.Z>=0?hi.Z:lo.Z);
            double sLo=lower.Dot(v),sHi=upper.Dot(v),move=shift.Dot(v);
            return Clip(sLo+move-tHi,sLo-tHi)&&Clip(tLo-sHi-move,tLo-sHi);
        }
        D ab=b-a,bc=d-b,ca=a-d;
        if(!Axis(x)||!Axis(y)||!Axis(z))return EnvelopeContact.Clear;
        coordinate=false;
        if(!Axis(ab.Cross(d-a))||
            !Axis(ab.Cross(x))||!Axis(ab.Cross(y))||!Axis(ab.Cross(z))||
            !Axis(bc.Cross(x))||!Axis(bc.Cross(y))||!Axis(bc.Cross(z))||
            !Axis(ca.Cross(x))||!Axis(ca.Cross(y))||!Axis(ca.Cross(z)))
            return EnvelopeContact.Clear;
        // A new Clear is possible only from an independent, outward
        // coordinate-axis certificate; never tighten the uncertain oblique axes.
        if(refine&&CoordinateSeparated(c,box,t))return EnvelopeContact.Clear;
        return initial?EnvelopeContact.InitialContact:EnvelopeContact.Impact;
    }

    private static double Down(double x)=>Math.BitDecrement(x);
    private static double Up(double x)=>Math.BitIncrement(x);

    // Lower bounds of the two exact endpoint gaps yield a lower bound
    // on their affine interpolation. Intersect conservative time windows
    // of those lower bounds. Use these windows alone, not the original
    // approximate oblique-axis intervals, for any additional rejection.
    private static bool CoordinateSeparated(NativeRootChord c,SampleBodyBox box,in MotionTriangle t)
    {
        double enter=0,exit=1;
        bool Clip(double g0,double g1)
        {
            if(g0>Slack&&g1>Slack)return false;
            if(g0>Slack)
                enter=Math.Max(enter,Down(Down(g0-Slack)/Up(g0-g1)));
            else if(g1>Slack)
            {
                double den=Down(g1-g0);
                if(den>0)exit=Math.Min(exit,Up(Up(Slack-g0)/den));
            }
            return enter<=exit;
        }
        for(int j=0;j<3;j++)
        {
            double low=Math.Min(t.A[j],Math.Min(t.B[j],t.C[j]));
            double high=Math.Max(t.A[j],Math.Max(t.B[j],t.C[j]));
            double a=Down((double)box.Lo[j]-high),b=Down(low-box.Hi[j]);
            double forward=Down((double)c.End[j]-c.Start[j]);
            double reverse=Down((double)c.Start[j]-c.End[j]);
            if(!Clip(Down(a+reverse),a)||!Clip(Down(b+forward),b))return true;
        }
        return false;
    }
}
#endif
