#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct SpatialTriangle(uint Object,uint Part,int Index,
    MotionTriangle Triangle,ObstacleEvidence Evidence);
internal enum SpatialQueryKind { Candidates,Invalid,Stale,OutsideCoverage,Budget }
internal readonly record struct SpatialQuery(SpatialQueryKind Kind,int Count,int Work,GeometryGap Gaps);

// Immutable world-space broadphase over an explicitly supplied inventory.
// Candidates means enumeration of that inventory, never physical clearance.
// Native lifetime, import completeness, dynamic motion and material gaps
// remain independent. A caller must retire this index on relevant mutation.
internal sealed class CameraSpatialIndex
{
    internal const int MaxEntries=65536;
    private const int LeafSize=8;
    private readonly record struct Entry(SpatialTriangle Item,Vector3 Lo,Vector3 Hi);
    private readonly record struct Node(Vector3 Lo,Vector3 Hi,int First,int Count,int Left,int Right);
    private readonly Entry[] _entries;
    private readonly Node[] _nodes;
    private int _used;
    private readonly Vector3 _lo,_hi;
    internal GeometryRevision Revision { get; }
    internal GeometryGap Gaps { get; }
    internal int Count=>_entries.Length;

    private CameraSpatialIndex(GeometryRevision revision,Vector3 lo,Vector3 hi,Entry[] entries,GeometryGap gaps)
    {
        Revision=revision; _lo=lo; _hi=hi; _entries=entries;
        Gaps=gaps|GeometryGap.SceneInventory;
        // Median splits halve the count until <= LeafSize. A complete
        // binary tree at that maximum depth bounds all occupied nodes.
        int leaves=(int)BitOperations.RoundUpToPowerOf2((uint)((entries.Length+LeafSize-1)/LeafSize));
        _nodes=entries.Length==0?Array.Empty<Node>():new Node[2*leaves-1];
        if (entries.Length!=0) Build(0,entries.Length);
    }
    private static bool Ordered(Vector3 lo,Vector3 hi) =>
        FiniteWallFace.Finite(lo)&&FiniteWallFace.Finite(hi)&&lo.X<=hi.X&&lo.Y<=hi.Y&&lo.Z<=hi.Z;
    private static bool Touches(Vector3 a,Vector3 b,Vector3 c,Vector3 d) =>
        a.X<=d.X&&b.X>=c.X&&a.Y<=d.Y&&b.Y>=c.Y&&a.Z<=d.Z&&b.Z>=c.Z;
    private static bool Contains(Vector3 a,Vector3 b,Vector3 c,Vector3 d) =>
        a.X<=c.X&&a.Y<=c.Y&&a.Z<=c.Z&&b.X>=d.X&&b.Y>=d.Y&&b.Z>=d.Z;

    internal static CameraSpatialIndex? Create(GeometryRevision revision,Vector3 lo,Vector3 hi,
        ReadOnlySpan<SpatialTriangle> input,GeometryGap gaps)
    {
        if (revision.Session==0||revision.Scene==0||revision.Revision==0||!Ordered(lo,hi)||
            input.Length>MaxEntries) return null;
        var entries=new Entry[input.Length];
        for(int i=0;i<input.Length;i++)
        {
            var item=input[i]; var t=item.Triangle;
            if (item.Object==0||item.Part==0||item.Index<0||
                !FiniteWallFace.Finite(t.A)||!FiniteWallFace.Finite(t.B)||!FiniteWallFace.Finite(t.C))
                return null;
            Vector3 min=Vector3.Min(t.A,Vector3.Min(t.B,t.C)), max=Vector3.Max(t.A,Vector3.Max(t.B,t.C));
            if (!Touches(lo,hi,min,max)) return null;
            if(!CameraRegionalSweep.Supported(t))gaps|=GeometryGap.Malformed;
            entries[i]=new(item,min,max);
        }
        // Sort the owned array before building the spatial tree; duplicate
        // keys are adjacent. No auxiliary per-entry hash allocation.
        Array.Sort(entries,IdentityOrder);
        for(int i=1;i<entries.Length;i++)
            if(CompareIdentity(entries[i-1],entries[i])==0)return null;
        return new(revision,lo,hi,entries,gaps);
    }
    private static int CompareIdentity(Entry a,Entry b)
    {
        int c=a.Item.Object.CompareTo(b.Item.Object);if(c!=0)return c;
        c=a.Item.Part.CompareTo(b.Item.Part);return c!=0?c:a.Item.Index.CompareTo(b.Item.Index);
    }
    private static readonly IComparer<Entry> IdentityOrder=Comparer<Entry>.Create(CompareIdentity);
    private static double Axis(Vector3 p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    private static IComparer<Entry> ComparerFor(int axis)=>Comparer<Entry>.Create((a,b)=>
    {
        int c=(Axis(a.Lo,axis)+Axis(a.Hi,axis)).CompareTo(Axis(b.Lo,axis)+Axis(b.Hi,axis));
        if(c!=0)return c;
        c=a.Item.Object.CompareTo(b.Item.Object); if(c!=0)return c;
        c=a.Item.Part.CompareTo(b.Item.Part); return c!=0?c:a.Item.Index.CompareTo(b.Item.Index);
    });
    private static readonly IComparer<Entry>[] Orders={ComparerFor(0),ComparerFor(1),ComparerFor(2)};
    private int Build(int first,int count)
    {
        int node=_used++;
        Vector3 lo=_entries[first].Lo,hi=_entries[first].Hi;
        for(int i=first+1;i<first+count;i++)
        { lo=Vector3.Min(lo,_entries[i].Lo); hi=Vector3.Max(hi,_entries[i].Hi); }
        if(count<=LeafSize) { _nodes[node]=new(lo,hi,first,count,-1,-1); return node; }
        double x=(double)hi.X-lo.X,y=(double)hi.Y-lo.Y,z=(double)hi.Z-lo.Z;
        int axis=x>=y&&x>=z?0:y>=z?1:2;
        Array.Sort(_entries,first,count,Orders[axis]);
        int half=count/2,left=Build(first,half),right=Build(first+half,count-half);
        _nodes[node]=new(lo,hi,first,0,left,right);
        return node;
    }

    // Caller-owned output. On failure Count=0; any partially written slots
    // must be ignored. Exact inclusive AABB overlap, not a narrowphase hit.
    internal SpatialQuery Query(GeometryRevision current,Vector3 lo,Vector3 hi,
        Span<SpatialTriangle> output,int workLimit)
    {
        if(current!=Revision) return new(SpatialQueryKind.Stale,0,0,Gaps);
        if(!Ordered(lo,hi)||workLimit<=0) return new(SpatialQueryKind.Invalid,0,0,Gaps);
        if(!Contains(_lo,_hi,lo,hi)) return new(SpatialQueryKind.OutsideCoverage,0,0,Gaps);
        int count=0,work=0,top=0;
        Span<int> stack=stackalloc int[32]; // balanced tree, max depth <= 16
        if(_used!=0) stack[top++]=0;
        while(top>0)
        {
            if(work>=workLimit) return new(SpatialQueryKind.Budget,0,work,Gaps|GeometryGap.Budget);
            work++;
            var n=_nodes[stack[--top]];
            if(!Touches(lo,hi,n.Lo,n.Hi))continue;
            if(n.Left>=0)
            {
                if(top+2>stack.Length)return new(SpatialQueryKind.Budget,0,work,Gaps|GeometryGap.Budget);
                stack[top++]=n.Right; stack[top++]=n.Left;
                continue;
            }
            for(int i=n.First;i<n.First+n.Count;i++)
            {
                if(work>=workLimit)return new(SpatialQueryKind.Budget,0,work,Gaps|GeometryGap.Budget);
                work++;
                var e=_entries[i];
                if(!Touches(lo,hi,e.Lo,e.Hi))continue;
                if(count>=output.Length)return new(SpatialQueryKind.Budget,0,work,Gaps|GeometryGap.Budget);
                output[count++]=e.Item;
            }
        }
        return new(SpatialQueryKind.Candidates,count,work,Gaps);
    }
}
#endif
