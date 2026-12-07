#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal readonly record struct SpatialPartitionUpdate(int Partition,SpatialTriangle[] Entries);

// One game-thread owner, one scene and capture region. Explicit complete
// partition replacements, not an inferred dirty-object list. Old trees are
// immutable and shared internally; no tree or lease escapes this owner.
// The producer must identify ALL changed partitions before publication.
internal sealed class CameraSpatialStore
{
    internal const int PartitionCount=16;
    private readonly int _thread=Environment.CurrentManagedThreadId;
    private readonly ulong _session;
    private readonly uint _scene;
    private readonly Vector3 _lo,_hi;
    private CameraSpatialIndex[]? _trees;
    private ulong _high;
    private GeometryGap _gaps=GeometryGap.SceneInventory|GeometryGap.Dynamic;
    internal int LastRebuilt { get; private set; }
    internal GeometryRevision Revision=>_trees==null?default:new(_session,_scene,_high);

    internal CameraSpatialStore(ulong session,uint scene,Vector3 lo,Vector3 hi)
    { _session=session; _scene=scene; _lo=lo; _hi=hi; }

    // Hash the complete object identity; all its parts travel together.
    internal static int PartitionFor(uint obj)=>(int)((obj^(obj>>20))&(PartitionCount-1));
    private bool OnThread=>Environment.CurrentManagedThreadId==_thread;
    private bool Valid(GeometryRevision r)=>_session!=0&&_scene!=0&&
        r.Session==_session&&r.Scene==_scene&&r.Revision>_high;
    internal void Invalidate()
    {
        if (!OnThread)return;
        _trees=null; LastRebuilt=0;
        _gaps|=GeometryGap.SceneInventory|GeometryGap.Dynamic;
    }

    // Full observed baseline or recovery. Never republish an earlier revision.
    internal bool Reset(GeometryRevision next,ReadOnlySpan<SpatialTriangle> entries,GeometryGap gaps)
    {
        if(!OnThread)return false;
        bool valid=Valid(next);
        Invalidate();
        if(!valid)return false;
        _high=next.Revision;
        if(entries.Length>CameraSpatialIndex.MaxEntries)return false;
        var buckets=new List<SpatialTriangle>[PartitionCount];
        for(int i=0;i<buckets.Length;i++)buckets[i]=new();
        foreach(var item in entries)buckets[PartitionFor(item.Object)].Add(item);
        var trees=new CameraSpatialIndex[PartitionCount];
        for(int i=0;i<trees.Length;i++)
        {
            var tree=CameraSpatialIndex.Create(next,_lo,_hi,buckets[i].ToArray(),gaps);
            if(tree==null)return false;
            trees[i]=tree;
        }
        _gaps=gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic;
        foreach(var tree in trees)_gaps|=tree.Gaps;
        _trees=trees; LastRebuilt=PartitionCount;
        return true;
    }

    // Atomic delta publication. Every listed partition is a COMPLETE new
    // inventory for that shard, including unchanged occupants and removals.
    // A malformed/stale/missing revision retires the baseline, never falls
    // back to stale geometry. Unlisted partitions are caller-attested only.
    internal bool Apply(GeometryRevision expected,GeometryRevision next,
        ReadOnlySpan<SpatialPartitionUpdate> changes,GeometryGap gaps)
    {
        if(!OnThread)return false;
        var old=_trees;
        bool valid=old!=null&&expected==Revision&&Valid(next)&&
            _high!=ulong.MaxValue&&next.Revision==_high+1;
        var priorGaps=_gaps;
        Invalidate();
        if(!valid||old==null)return false;
        _high=next.Revision;
        if(changes.Length==0||changes.Length>PartitionCount)return false;
        int total=0;
        foreach(var tree in old)total+=tree.Count;
        int mask=0;
        foreach(var change in changes)
        {
            int p=change.Partition;
            if((uint)p>=PartitionCount||(mask&(1<<p))!=0||change.Entries==null||
                change.Entries.Length>CameraSpatialIndex.MaxEntries)return false;
            mask|=1<<p;
            foreach(var item in change.Entries)
                if(PartitionFor(item.Object)!=p)return false;
            total+=change.Entries.Length-old[p].Count;
        }
        // Validate aggregate size before allocating any replacement tree.
        if(total>CameraSpatialIndex.MaxEntries)return false;
        var trees=(CameraSpatialIndex[])old.Clone();
        foreach(var change in changes)
        {
            int p=change.Partition;
            var tree=CameraSpatialIndex.Create(next,_lo,_hi,change.Entries,gaps);
            if(tree==null)return false;
            trees[p]=tree;
        }
        // Old evidence cannot be cleared by a partial replacement.
        _gaps=priorGaps|gaps|GeometryGap.SceneInventory|GeometryGap.Dynamic;
        foreach(var tree in trees)_gaps|=tree.Gaps;
        _trees=trees; LastRebuilt=changes.Length;
        return true;
    }

    // Charge every shard plus its internal traversal to the same work limit.
    // Failure makes all partial output unusable, including earlier shards.
    internal SpatialQuery Query(GeometryRevision current,Vector3 lo,Vector3 hi,
        Span<SpatialTriangle> output,int workLimit)
    {
        var trees=_trees;
        if(!OnThread||trees==null||current!=Revision)
            return new(SpatialQueryKind.Stale,0,0,GeometryGap.SceneInventory|GeometryGap.Dynamic);
        if(workLimit<=0)return new(SpatialQueryKind.Invalid,0,0,_gaps);
        int count=0,work=0;
        foreach(var tree in trees)
        {
            if(work>=workLimit-1)return new(SpatialQueryKind.Budget,0,work,_gaps|GeometryGap.Budget);
            work++;
            var q=tree.Query(tree.Revision,lo,hi,output[count..],workLimit-work);
            work+=q.Work;
            if(q.Kind!=SpatialQueryKind.Candidates)return new(q.Kind,0,work,_gaps|q.Gaps);
            count+=q.Count;
        }
        return new(SpatialQueryKind.Candidates,count,work,_gaps);
    }
}
#endif
