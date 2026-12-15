#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Additive, positive-only experiment. Never treats partial pose or tile
// observations as clear, and never supplies movement or recovery permission.
internal readonly record struct ReleaseWallBracket(int Face,Vector3 Near,Vector3 Beyond,
    Vector3 DesiredNear,Vector3 DesiredBeyond,Vector3? ReliefWitness=null);
internal static class ReleaseWallPolicy
{
    internal const int MaxFaces=32,MaxBoxes=32,MaxPairs=256;
    // Dominant horizontal normal component for projecting onto the
    // finite triangle. A rotated vertical wall is not an axis-aligned wall.
    internal static int Axis(in MotionTriangle t)
    {
        if(!CameraRegionalSweep.Supported(t))return -1;
        Vector3 n=Vector3.Normalize(Vector3.Cross(t.B-t.A,t.C-t.A));
        if(!SampleBodyBox.Point(n)||MathF.Abs(n.Z)>1e-5f)return -1;
        return MathF.Abs(n.X)>=MathF.Abs(n.Y)?0:1;
    }
    internal static bool Bracket(Vector3 root,Vector2 wish,float height,in MotionTriangle face,int axis,
        out Vector3 near,out Vector3 beyond)
    {
        near=beyond=default;
        Vector3 normal=Vector3.Normalize(Vector3.Cross(face.B-face.A,face.C-face.A));
        double d=(double)normal.X*wish.X+(double)normal.Y*wish.Y;
        if(!double.IsFinite(d)||Math.Abs(d)<.15)return false;
        double z=(double)root.Z+height*.5;
        double t=((face.A.X-(double)root.X)*normal.X+
            (face.A.Y-(double)root.Y)*normal.Y+(face.A.Z-z)*normal.Z)/d;
        double lo=t-Math.Min(.22,Math.Abs(t*d)*.5)/Math.Abs(d),hi=t+.05/Math.Abs(d);
        if(lo<.01||hi>2||!double.IsFinite(t))return false;
        Vector3 At(double x)=>new((float)(root.X+wish.X*x),(float)(root.Y+wish.Y*x),root.Z);
        Vector3 mid=At(t);mid.Z=(float)z;
        if(!ActorEscapeProjection.Interior(mid,face,1-axis,2))return false;
        near=At(lo);beyond=At(hi);
        return SampleBodyBox.Point(near)&&SampleBodyBox.Point(beyond);
    }
    internal static bool TryFind(ReadOnlySpan<SampleBodyBox> boxes,ReadOnlySpan<MotionTriangle> faces,
        Vector3 root,Vector3 desired,Vector2 wish,float distance,float height,out ReleaseWallBracket bracket,
        CameraEnvelope? eye=null,CameraEnvelope? reference=null,bool routeSelection=false)
    {
        bracket=default;
        if((boxes.IsEmpty&&!eye.HasValue)||boxes.Length>MaxBoxes||faces.IsEmpty||faces.Length>MaxFaces||
            !SampleBodyBox.Point(root)||!SampleBodyBox.Point(desired)||
            root.Z!=desired.Z||Vector3.DistanceSquared(root,desired)>.0004f||
            !float.IsFinite(distance)||distance<(routeSelection ? .001f : .1f)||distance>(routeSelection?1.25f:.25f)||
            !float.IsFinite(height)||height<=0||height>4||
            !float.IsFinite(wish.X)||!float.IsFinite(wish.Y)||
            MathF.Abs(wish.LengthSquared()-1)>.001f)return false;
        foreach(ref readonly var box in boxes)if(!box.Supported)return false;
        Vector3 delta=new(wish*distance,0);
        int work=0;
        for(int i=0;i<faces.Length;i++)
        {
            ref readonly var t=ref faces[i];int axis=Axis(t);
            // Filter on the finite physical plane first. No SAT work on
            // unrelated walls. A native clear/blocked bracket is still required.
            if(axis<0||!Bracket(root,wish,height,t,axis,out var near,out var beyond)||
                !Bracket(desired,wish,height,t,axis,out var dn,out var db))continue;
            bool eyeContact=false;
            if(eye is { } e&&e.TryTranslate(desired-root,out var shifted))
            {
                bool Inward(CameraEnvelope pose,MotionTriangle face)
                {
                    var hit=pose.SweepTriangle(face.A,face.B,face.C,delta,out _);
                    if(hit==EnvelopeContact.Impact)return true;
                    // Only an observed local clear-side witness may classify
                    // inward motion from an existing eye overlap.
                    return hit==EnvelopeContact.InitialContact&&reference is { } r&&
                        r.DirectionFromClearSide(face.A,face.B,face.C,delta)==ContactDirection.Inward;
                }
                eyeContact=Inward(e,t)||Inward(shifted,t);
            }
            if(eyeContact){bracket=new(i,near,beyond,dn,db);return true;}
            bool initial=false,impact=false;
            foreach(ref readonly var box in boxes)
            {
                if(++work>MaxPairs)return false;
                var b=DeclaredDirectionalSlideReference.Shift(box,root,desired);
                var a0=BodyBoxSweep.Classify(new(root,root),box,t);
                var b0=BodyBoxSweep.Classify(new(desired,desired),b,t);
                if(a0==EnvelopeContact.Invalid||b0==EnvelopeContact.Invalid)return false;
                if(a0!=EnvelopeContact.Clear||b0!=EnvelopeContact.Clear){initial=true;break;}
                var a=BodyBoxSweep.Classify(new(root+delta,root),box,t);
                var c=BodyBoxSweep.Classify(new(desired+delta,desired),b,t);
                if(a==EnvelopeContact.Invalid||c==EnvelopeContact.Invalid)return false;
                impact|=a!=EnvelopeContact.Clear||c!=EnvelopeContact.Clear;
            }
            // A body overlap with unknown side does not imply a new impact.
            // Unrelated initial contacts do not suppress a new wall witness.
            if(!initial&&impact){bracket=new(i,near,beyond,dn,db);return true;}
        }
        return false;
    }
    internal static bool Corroborated(int near,int beyond,int desiredNear,int desiredBeyond)=>
        near==1&&beyond==0&&desiredNear==1&&desiredBeyond==0;
}
#endif
