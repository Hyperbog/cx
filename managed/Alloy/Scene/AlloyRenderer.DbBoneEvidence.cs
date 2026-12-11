#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Alloy;

// Same-owner-thread observation only. No stage lease or GPU fence.
// Publication serial counts actual calls, not renderer frame intervals.
internal readonly record struct PalettePoseEvidence(uint Owner,uint Scene,long Frame,int Thread,
    long Begin,long Solve,long RunGeneration,uint Driver=0);
internal readonly record struct DbBoneEvidence(int Slot,long Allocation,uint Part,long Write,
    long Publication,long PublishedWrite,long PreviousWrite,PalettePoseEvidence Pose=default,
    PalettePoseEvidence PublishedPose=default,PalettePoseEvidence PreviousPose=default)
{
    internal bool CurrentPublished=>Allocation>0&&Part!=0&&Write>0&&
        Publication>0&&PublishedWrite==Write&&PreviousWrite>0;
}

public sealed unsafe partial class AlloyRenderer
{
    private static readonly Dictionary<int,DbBoneEvidence> _dbBoneEvidence=new();
    private static long _dbBoneRevision;
    private static long NextDbBoneRevision()
    {
        if(_dbBoneRevision==long.MaxValue)return 0;
        return ++_dbBoneRevision;
    }
    private static void NoteDbBoneAllocation(int slot)
        =>_dbBoneEvidence[slot]=new(slot,NextDbBoneRevision(),0,0,0,0,0);

    // Invalidate ownership on every mutable span/ref acquisition,
    // even if the caller writes the same bytes. Whole-skin solve must
    // explicitly establish its completed producer after this edge.
    private static void NoteDbBoneWrite(int slot)
    {
        if(_dbBoneEvidence.TryGetValue(slot,out var e))
            _dbBoneEvidence[slot]=e with { Part=0,Write=NextDbBoneRevision(),Pose=default };
    }
    internal static void NoteDbBoneSolved(int slot,uint part,PalettePoseEvidence pose=default)
    {
        if(_dbBoneEvidence.TryGetValue(slot,out var e)&&e.Allocation>0&&e.Write>0&&part!=0)
            _dbBoneEvidence[slot]=e with { Part=part,Pose=pose };
    }
    private static void NoteDbBonePublication(int slot,long publication,bool fresh)
    {
        if(!_dbBoneEvidence.TryGetValue(slot,out var e))return;
        _dbBoneEvidence[slot]=e with { Publication=publication,
            PreviousWrite=fresh?e.Write:e.PublishedWrite,PublishedWrite=e.Write,
            PreviousPose=fresh?e.Pose:e.PublishedPose,PublishedPose=e.Pose };
    }
    internal static bool TryDbBoneEvidence(int at,uint part,out DbBoneEvidence e)
    {
        e=default;
        if(at<0||at%BoneCount!=0||part==0)return false;
        int s=at/BoneCount;
        if(s>=_boneTop||s>=_dbStage.Length||_boneOwner[s]!=DbBoneOwner||
            !_dbLive.Contains(s)||!_dbBoneEvidence.TryGetValue(s,out var stamp)||
            stamp.Allocation<=0||stamp.Write<=0||stamp.Part!=part)return false;
        e=stamp;return true;
    }
    internal static bool DbBoneEvidenceMatches(int at,DbBoneEvidence expected,ReadOnlySpan<Matrix4x4> palette)
    {
        if(!TryDbBoneEvidence(at,expected.Part,out var current)||current!=expected||
            palette.Length!=BoneCount)return false;
        ReadOnlySpan<Matrix4x4> now=Cell(_dbStage.Span,at,BoneCount);
        return now.SequenceEqual(palette);
    }
}
#endif
