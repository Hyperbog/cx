#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using CX.Alloy.Db;
using CX.Services.WorldCollision;

namespace CX.Alloy;

public sealed partial class AlloyRenderer
{
    private static void ObserveWallFrame(in Matrix4x4 vp, int groups)
    {
        if (_capturing || !WallFrameTrace.Active || WallFrameTrace.WallPart < 0) return;
        try
        {
            WallFrameTrace.Geometry(vp, _eyePos);
            int end = _gStart[groups - 1] + _gLen[groups - 1];
            for (int draw = 0; draw < end; draw++)
            {
                int slot = _dSlot[draw];
                if (DbSlot(slot) && _oDbPart[slot] == WallFrameTrace.WallPart)
                    WallFrameTrace.Staged(_dData[slot].Alpha, _dData[slot].Dissolve);
            }
        }
        catch (Exception ex) { WallFrameTrace.Fault(ex); }
    }

    private static void ObserveWallIssue(int start, int length, bool indirect)
    {
        int part = WallFrameTrace.WallPart;
        if (part < 0) return;
        try
        {
            ReadOnlySpan<Matrix4x4> palettes = MemoryMarshal.Cast<BonePalette, Matrix4x4>(_boneStage.Span);
            for (int draw = start; draw < start + length; draw++)
            {
                int slot = _dSlot[draw];
                if (!DbSlot(slot)) continue;
                int drawPart = _oDbPart[slot];
                if (drawPart == part) WallFrameTrace.Issued(indirect);
                if (!WallFrameTrace.BodyDraw(drawPart, slot, indirect)) continue;
                int recipe = _oDbRecipe[slot], bone = _oBone[slot];
                if (recipe < 0 || DrawRecipe.Mesh(recipe) is not { } mesh ||
                    _dCount[draw] != mesh.Indices.Length || _dOff[draw] != _cOff[slot] ||
                    _dBase[draw] != _cBase[slot] ||
                    ContentPrograms.MayMove((int)_oFeat[slot * 4]))
                { WallFrameTrace.SkipPart(); continue; }
                var skin = bone < 0 ? null : DbAnim.PartSkin(drawPart);
                if (bone >= 0 && (skin == null || bone + BoneCount > palettes.Length))
                { WallFrameTrace.SkipPart(); continue; }
                WallFrameTrace.SamplePart(drawPart, mesh, _dData[slot].Model, skin,
                    bone >= 0 ? palettes.Slice(bone, BoneCount) : default);
            }
        }
        catch (Exception ex) { WallFrameTrace.Fault(ex); }
    }
}
#endif
