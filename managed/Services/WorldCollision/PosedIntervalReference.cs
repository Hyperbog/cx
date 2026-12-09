#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Mathematical inputs, not a lease on the renderer or native movement.
// All radii enclose Euclidean distance; L1 bind/translation bounds are
// conservative inputs to the Euclidean operator norm gain.
internal readonly record struct PoseRangeLink(uint Owner,uint Part,uint Parent,
    int Missing,AnimationLinkRange Range);

internal static class PosedIntervalReference
{
    private const double Limit=CameraRegionalSweep.CoordinateLimit;
    private static double Up(double x)=>Math.BitIncrement(x);
    private static bool Valid(double x)=>double.IsFinite(x)&&x>=0&&x<=Limit;

    // A float*float product is exact in double. Bound each subsequent
    // signed addition outward before taking absolute maxima. No claim
    // about the rounding of the renderer's actual float instructions.
    internal static bool BindRadius(Vector3 p,Matrix4x4 m,out double radius)
    {
        radius=0;
        if(m.M14!=0||m.M24!=0||m.M34!=0||m.M44!=1)return false;
        static double AbsDot(Vector3 p,float a,float b,float c,float t)
        {
            double x=(double)p.X*a,y=(double)p.Y*b,z=(double)p.Z*c;
            double lo=Math.BitDecrement(Math.BitDecrement(Math.BitDecrement(x+y)+z)+t);
            double hi=Up(Up(Up(x+y)+z)+t);
            return Math.Max(Math.Abs(lo),Math.Abs(hi));
        }
        double x=AbsDot(p,m.M11,m.M21,m.M31,m.M41);
        double y=AbsDot(p,m.M12,m.M22,m.M32,m.M42);
        double z=AbsDot(p,m.M13,m.M23,m.M33,m.M43);
        if(!Valid(x)||!Valid(y)||!Valid(z))return false;
        radius=Up(Up(x+y)+z);return Valid(radius);
    }

    // Leaf to common anchor, with independently DECLARED translation
    // and linear gain for each link. A missing bound is a refusal.
    internal static bool PathRadius(double initial,ReadOnlySpan<PoseRangeLink> links,
        uint leaf,uint owner,ref int work,int budget,out double radius)
    {
        radius=0;
        if(!Valid(initial)||leaf==0||owner==0||links.Length==0||links.Length>256)return false;
        double r=initial;uint expected=leaf;
        for(int i=0;i<links.Length;i++)
        {
            if(work>=budget)return false;work++;
            var l=links[i];
            if(expected==0||l.Part!=expected||l.Owner!=owner||l.Missing!=0||
                l.Parent==l.Part||!AnimationTrackRange.Radius(l.Range,r,out r))return false;
            expected=l.Parent;
        }
        if(expected!=0)return false;
        radius=r;return true;
    }

    // Anchor origin is preserved by plain attachments. For a graft
    // gain bounds the child's own scale times rotation norm; multiply
    // by the anchor gain (which bounds its first-row scale). For an
    // independent rider gain is its DECLARED absolute world linear gain.
    // No division by an animated, possibly vanishing anchor scale.
    internal static bool AttachmentRange(AnimationLinkRange anchor,bool graft,double gain,
        out AnimationLinkRange result)
    {
        result=default;
        if(!Valid(anchor.Translation)||!Valid(anchor.Gain)||!Valid(gain))return false;
        if(graft)return AnimationTrackRange.Compose(anchor,new(0,gain),out result);
        result=new(anchor.Translation,gain);return true;
    }

    // Each influence must already be bounded about ONE actor root.
    // Do not normalize approximate arena weights. For world-space use,
    // the actor translation term must also account for the weight sum.
    internal static bool WeightedRadius(ReadOnlySpan<double> radii,double weightUpper,
        double declaredError,out double radius)
    {
        radius=0;
        if(!Valid(weightUpper)||weightUpper<=0||!Valid(declaredError)||
            !ActorMotionReference.BlendRadius(radii,out double max))return false;
        radius=Up(Up(max*weightUpper)+declaredError);
        return Valid(radius);
    }
}
#endif
