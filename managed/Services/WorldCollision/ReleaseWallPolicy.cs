#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Additive, positive-only experiment. Never treats partial pose or tile
// observations as clear, and never supplies movement or recovery permission.
internal readonly record struct ReleaseWallBracket(int Face,Vector3 Near,Vector3 Beyond,
    Vector3 DesiredNear,Vector3 DesiredBeyond);
internal static class ReleaseWallPolicy
{
    internal const int MaxFaces=32,MaxBoxes=32,MaxPairs=256;
    internal static int Axis(in MotionTriangle t)
    {
        if(!CameraRegionalSweep.Supported(t))return -1;
        for(int j=0;j<2;j++)if(t.A[j]==t.B[j]&&t.A[j]==t.C[j])return j;
        return -1;
    }
    private static bool Bracket(Vector3 root,Vector2 wish,float height,in MotionTriangle face,int axis,
        out Vector3 near,out Vector3 beyond)
    {
        near=beyond=default;
        double d=axis==0?wish.X:wish.Y;
        if(Math.Abs(d)<.15)return false;
        double t=((double)face.A[axis]-root[axis])/d;
        double lo=t-Math.Min(.22,Math.Abs(t*d)*.5)/Math.Abs(d),hi=t+.05/Math.Abs(d);
        if(lo<.01||hi>2||!double.IsFinite(t))return false;
        Vector3 At(double x)=>new((float)(root.X+wish.X*x),(float)(root.Y+wish.Y*x),root.Z);
        Vector3 mid=At(t);mid[axis]=face.A[axis];mid.Z=(float)((double)root.Z+height*.5);
        if(!ActorEscapeProjection.Interior(mid,face,1-axis,2))return false;
        near=At(lo);beyond=At(hi);
        return SampleBodyBox.Point(near)&&SampleBodyBox.Point(beyond);
    }
    internal static bool TryFind(ReadOnlySpan<SampleBodyBox> boxes,ReadOnlySpan<MotionTriangle> faces,
        Vector3 root,Vector3 desired,Vector2 wish,float distance,float height,out ReleaseWallBracket bracket)
    {
        bracket=default;
        if(boxes.IsEmpty||boxes.Length>MaxBoxes||faces.IsEmpty||faces.Length>MaxFaces||
            boxes.Length*faces.Length>MaxPairs||!SampleBodyBox.Point(root)||!SampleBodyBox.Point(desired)||
            root.Z!=desired.Z||Vector3.DistanceSquared(root,desired)>.0004f||
            !float.IsFinite(distance)||distance<.1f||distance>.25f||
            !float.IsFinite(height)||height<=0||height>4||
            !float.IsFinite(wish.X)||!float.IsFinite(wish.Y)||
            MathF.Abs(wish.LengthSquared()-1)>.001f)return false;
        Vector3 delta=new(wish*distance,0);
        // Any sampled initial wall contact defers the entire decision to
        // native movement. This is deliberately not an escape override.
        foreach(ref readonly var t in faces)
        {
            if(Axis(t)<0)return false;
            foreach(ref readonly var box in boxes)
            {
                if(!box.Supported)return false;
                var b=DeclaredDirectionalSlideReference.Shift(box,root,desired);
                if(BodyBoxSweep.Classify(new(root,root),box,t)!=EnvelopeContact.Clear||
                    BodyBoxSweep.Classify(new(desired,desired),b,t)!=EnvelopeContact.Clear)return false;
            }
        }
        for(int i=0;i<faces.Length;i++)
        {
            ref readonly var t=ref faces[i];int axis=Axis(t);
            if(!Bracket(root,wish,height,t,axis,out var near,out var beyond)||
                !Bracket(desired,wish,height,t,axis,out var dn,out var db))continue;
            bool contact=false;
            foreach(ref readonly var box in boxes)
            {
                var b=DeclaredDirectionalSlideReference.Shift(box,root,desired);
                // Reverse the fixed-box chord to use the existing end-box
                // SAT kernel without reconstructing the qualified geometry.
                var a=BodyBoxSweep.Classify(new(root+delta,root),box,t);
                var c=BodyBoxSweep.Classify(new(desired+delta,desired),b,t);
                if(a==EnvelopeContact.Invalid||c==EnvelopeContact.Invalid)return false;
                contact|=a!=EnvelopeContact.Clear||c!=EnvelopeContact.Clear;
            }
            if(contact){bracket=new(i,near,beyond,dn,db);return true;}
        }
        return false;
    }
    internal static bool Corroborated(int near,int beyond,int desiredNear,int desiredBeyond)=>
        near==1&&beyond==0&&desiredNear==1&&desiredBeyond==0;
}
#endif
