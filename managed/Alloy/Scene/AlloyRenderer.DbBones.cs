using CX.Engine;
using CX.Framework;
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace CX.Alloy;

/// <summary>The bone-slot claim for database parts: the palette lives in the renderer's own bone stage, the
/// block <c>Issue.UploadBones</c> sends and <c>feat.y</c> indexes, with <c>SceneDb.PartBoneBase</c> carrying the
/// slot number. The owner is <see cref="DbBoneOwner"/>, below zero, so <c>FreeBoneSlot</c> and
/// <c>PoseSkinned</c>'s orphan sweep both skip it: sticky while the part holds it, as the shadow bake needs.</summary>
public sealed unsafe partial class AlloyRenderer
{
    /// <summary>The owner marker a database bone slot carries.</summary>
    private const int DbBoneOwner = -2;

    /// <summary>Slots the database stage starts at before it doubles.</summary>
    private const int FirstDbSlots = 16;

    /// <summary>Claim a bone slot for a database part, or -1 when the stage cannot grow (the caller counts it
    /// and the part draws rigid, which is its rest pose).</summary>
    internal static int DbAllocBone()
    {
        int s = AllocBoneSlot(DbBoneOwner);
        if (s < 0) return -1;
        if (!EnsureDbStage(s + 1)) { DbFreeBone(s); return -1; }
        _dbLive.Add(s);
        _dbFresh.Add(s);
#if CX_CONTACT_CAPTURE
        NoteDbBoneAllocation(s);
#endif
        return s;
    }

    /// <summary>
    /// Where slot <paramref name="slot"/>'s 64 matrices live: a stage of this file's OWN, not the pair
    /// <c>PoseSkinned</c> ping-pongs, because the two run on different clocks -- a palette is solved on the
    /// GAME thread at the end of the animate step, and <c>PoseSkinned</c> swaps the pair once per frame after
    /// that. <see cref="DbBonePublish"/> copies from here into whichever buffer the frame is about to upload.
    /// </summary>
    internal static ref BonePalette DbBoneStage(int slot)
    {
        // A DbAllocBone slot already has its room; this is the belt, the bounds-checked index the brace.
        EnsureDbStage(slot + 1);
        #if CX_CONTACT_CAPTURE
        NoteDbBoneWrite(slot);
        #endif
        return ref _dbStage.Span[slot];
    }

    /// <summary>The <paramref name="count"/> matrices at ABSOLUTE bone index <paramref name="at"/> in the DB
    /// stage, empty when the stage will not grow that far. A rigged dangly part's cell is one run inside a
    /// slot; a whole skin's base is its slot's bone 0.</summary>
    internal static Span<Matrix4x4> DbBoneCell(int at, int count)
    {
        if (at < 0 || count <= 0 || !EnsureDbStage(at / BoneCount + 1)) return default;
        #if CX_CONTACT_CAPTURE
        NoteDbBoneWrite(at/BoneCount);
        #endif
        return Cell(_dbStage.Span, at, count);
    }

    /// <summary>Make the <paramref name="count"/> bones at <paramref name="at"/> their own history. The first
    /// frame a part publishes into a slot already in use must not smear from whatever that cell last held, and
    /// <see cref="_dbFresh"/> can only say that about a whole slot.</summary>
    internal static void DbBoneSeedPrev(int at, int count)
    {
        Span<Matrix4x4> now = DbBoneCell(at, count);
        Span<Matrix4x4> prev = Cell(_dbPrev.Span, at, count);
        if (!now.IsEmpty && prev.Length == now.Length) now.CopyTo(prev);
    }

    /// <summary>One run of matrices inside <paramref name="stage"/>, bounded by the slot it starts in.</summary>
    private static Span<Matrix4x4> Cell(Span<BonePalette> stage, int at, int count)
    {
        if (at < 0 || count <= 0 || at / BoneCount >= stage.Length) return default;
        ref BonePalette p = ref stage[at / BoneCount];
        Span<Matrix4x4> all = p;
        int off = at % BoneCount;
        return all.Slice(off, Math.Min(count, BoneCount - off));
    }

#if CX_CONTACT_CAPTURE
    // Caller must be the DB pose owner thread. Do not allocate a slot or
    // grow the stage merely to read it. Copy, never lend a mutable stage span.
    internal static bool CopyDbSkinPalette(int at, Span<Matrix4x4> output)
    {
        if(at<0||at%BoneCount!=0||output.Length!=BoneCount)return false;
        int slot=at/BoneCount;
        if(slot>=_boneTop||slot>=_dbStage.Length||_boneOwner[slot]!=DbBoneOwner||
            !_dbLive.Contains(slot))return false;
        ReadOnlySpan<Matrix4x4> source=Cell(_dbStage.Span,at,BoneCount);
        if(source.Length!=output.Length)return false;
        source.CopyTo(output);return true;
    }
    // Compare with the CPU upload stage; not a GPU execution/readback claim.
    internal static bool DbPublishedSkinMatches(int at,ReadOnlySpan<Matrix4x4> expected)
    {
        if(at<0||at%BoneCount!=0||expected.Length!=BoneCount)return false;
        int slot=at/BoneCount;
        if(slot>=_boneTop||slot>=_boneStage.Length||_boneOwner[slot]!=DbBoneOwner||
            !_dbLive.Contains(slot)||_dbFresh.Contains(slot))return false;
        ref BonePalette p=ref _boneStage.Span[slot];
        for(int b=0;b<BoneCount;b++)if(p[b]!=expected[b])return false;
        return true;
    }
#endif

    private static NativeBuffer<BonePalette> _dbStage, _dbPrev;
    private static readonly System.Collections.Generic.HashSet<int> _dbLive = new();
    /// <summary>Slots claimed but not yet published, whose motion-vector history is their own first pose.</summary>
    private static readonly System.Collections.Generic.HashSet<int> _dbFresh = new();

    /// <summary>Room for <paramref name="want"/> slots in the DB stage and its history, doubling as the engine
    /// path's does. False, and neither stage offering the slot, when the allocation cannot be met.</summary>
    private static bool EnsureDbStage(int want)
    {
        if (want <= _dbStage.Length) return true;
        int cap = _dbStage.Length == 0 ? FirstDbSlots : _dbStage.Length;
        while (cap < want) cap *= 2;
        // History first: a stage longer than its history would offer a slot the history cannot answer for.
        return _dbPrev.Grow(cap) && _dbStage.Grow(cap);
    }

    /// <summary>
    /// Copy every live palette into the frame's upload buffer, and last frame's into the history one.
    /// Called from <c>PoseSkinned</c> immediately after its swap, which is the one moment both buffers mean
    /// what their names say.
    /// </summary>
    internal static void DbBonePublish()
    {
        if (_dbStage.Length == 0 || _dbLive.Count == 0) return;
        #if CX_CONTACT_CAPTURE
        long publication=NextDbBoneRevision();
        #endif
        foreach (int slot in _dbLive)
        {
            if (slot < 0 || slot >= _boneTop || slot >= _dbStage.Length || !EnsureBoneSlots(slot + 1)) continue;
            ref BonePalette now = ref _dbStage.Span[slot];
            ref BonePalette prev = ref _dbPrev.Span[slot];
            // A FRESH slot's history is its own pose, or a creature's first frame smears from whatever the
            // slot held before it.
            bool fresh=_dbFresh.Remove(slot);
            if (fresh) prev = now;
            _bonePrevStage.Span[slot] = prev;
            _boneStage.Span[slot] = now;
#if CX_CONTACT_CAPTURE
            NoteDbBonePublication(slot,publication,fresh);
#endif
            prev = now;
        }
    }

    /// <summary>Give a database bone slot back. Does what <c>FreeBoneSlot</c> does, which refuses a negative
    /// owner on purpose: such a slot is only ever released from here.</summary>
    internal static void DbFreeBone(int slot)
    {
        if (slot < 0 || slot >= _boneTop || _boneOwner[slot] != DbBoneOwner) return;
        _dbLive.Remove(slot);
        _dbFresh.Remove(slot);
#if CX_CONTACT_CAPTURE
        _dbBoneEvidence.Remove(slot);
#endif
        _boneOwner[slot] = -1;
        if (_boneFreeN < _boneFree.Length) _boneFree[_boneFreeN++] = slot;
    }
}
