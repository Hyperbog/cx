#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

// Finite contact-constrained digital selection. Same horizontal tangent
// projection as DeclaredDirectionalSlideReference and existing SAT sweeps.
// Native full-radius corroboration remains mandatory.
internal static class Rc3SlidePolicy
{
    private static Vector2 Wish(Vector2 right,float f,float s)=>new(right.X*s-right.Y*f,right.Y*s+right.X*f);
    private static bool Unit(Vector2 v)=>float.IsFinite(v.LengthSquared())&&MathF.Abs(v.LengthSquared()-1)<.001f;
    // A known original native refusal may yield an alternate direction
    // candidate, but it must never be published as an added client veto.
    internal static bool NativeBlockedBracket(int actual,int desired,int near,int beyond,bool current)
        =>current&&actual==0&&desired==0&&near==1&&beyond==0;
    internal static bool TrySelect(ReadOnlySpan<SampleBodyBox> boxes,ReadOnlySpan<MotionTriangle> faces,
        CameraEnvelope? eye,CameraEnvelope? clear,Vector3 root,Vector2 right,Vector2 wireRight,
        float f,float s,float distance,float height,in ReleaseWallBracket bracket,
        out GroundInputChoice choice,out Vector2 direction)
    {
        choice=default;direction=default;
        if(!Unit(right)||!Unit(wireRight)||MathF.Abs(f)!=1||MathF.Abs(s)!=1||
            !Rc3HostStepPolicy.StepLength(distance)||bracket.ReliefWitness.HasValue||
            (uint)bracket.Face>=(uint)faces.Length||boxes.Length>ReleaseWallPolicy.MaxBoxes||
            faces.Length>ReleaseWallPolicy.MaxFaces||boxes.Length*faces.Length>ReleaseWallPolicy.MaxPairs||
            (boxes.IsEmpty&&!eye.HasValue))return false;
        var requested=Vector2.Normalize(Wish(right,f,s));
        if(!ReleaseWallPolicy.TryFind(boxes,faces,root,root,requested,distance,height,out var match,
            eye,clear,routeSelection:false)||match!=bracket)return false;
        var t=faces[bracket.Face];
        double ax=(double)t.B.X-t.A.X,ay=(double)t.B.Y-t.A.Y,az=(double)t.B.Z-t.A.Z;
        double bx=(double)t.C.X-t.A.X,by=(double)t.C.Y-t.A.Y,bz=(double)t.C.Z-t.A.Z;
        double nx=ay*bz-az*by,ny=az*bx-ax*bz,nz=ax*by-ay*bx,nn=nx*nx+ny*ny;
        if(nz!=0||nn<=0||!double.IsFinite(nn))return false;
        if(!Rc3NativeTangentPolicy.TryProject(requested,nx,ny,out var projection))return false;
        Vector2 projected=Vector2.Normalize(projection);
        double toward=nx*((double)bracket.Beyond.X-bracket.Near.X)+ny*((double)bracket.Beyond.Y-bracket.Near.Y);
        if(toward==0||!double.IsFinite(toward))return false;
        Vector2 inward=new((float)(nx/Math.Sqrt(nn)*Math.Sign(toward)),(float)(ny/Math.Sqrt(nn)*Math.Sign(toward)));
        float best=.95f,length=MathF.Max(distance,.1f);
        // The wire cannot encode fractional projected length. Check
        // the entire normal lookahead of a supported held component.
        for(int i=0;i<2;i++)
        {
            float cf=i==0?f:0,cs=i==1?s:0;
            Vector2 d=Vector2.Normalize(Wish(wireRight,cf,cs));
            float score=Vector2.Dot(d,projected);
            if(!Unit(d)||score<=best||Vector2.Dot(d,requested)<=0||Vector2.Dot(d,inward)>1e-6f)continue;
            Vector3 delta=new(d*length,0),end=root+delta;
            bool safe=true;
            foreach(ref readonly var face in faces)
            {
                if(!CameraRegionalSweep.Supported(face)){safe=false;break;}
                if(eye is { } e&&e.SweepTriangle(face.A,face.B,face.C,delta,out _)!=EnvelopeContact.Clear)
                {safe=false;break;}
                foreach(ref readonly var box in boxes)
                    if(BodyBoxSweep.Classify(new(end,root),box,face)!=EnvelopeContact.Clear)
                    {safe=false;break;}
                if(!safe)break;
            }
            if(!safe)continue;
            best=score;direction=d;choice=new(cf,cs,GroundInputKind.ContactTangent);
        }
        return choice.Kind==GroundInputKind.ContactTangent;
    }
}
#endif
