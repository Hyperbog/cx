#if CX_CONTACT_CAPTURE
using System;
using CX.Alloy;
using CX.Alloy.Db;
using CX.Alloy.Mdl;

namespace CX.Services.WorldCollision;

[Flags]
internal enum ObstacleEvidence
{
    None=0, Door=1, MotionUnverified=2, OwnershipUnverified=4,
    MaterialUnverified=8, OpaqueRecipe=16, CutoutRecipe=32, BlendedRecipe=64,
    Water=128, AdditiveRecipe=256, HiddenOrFaded=512, EffectModel=1024,
    CustomShader=2048
}

/// <summary>Game-thread observation, not a declaration of solid or passable.
/// Material pass and hit-test alpha are not obstacle semantics. Keep ambiguous
/// mesh surfaces; exclude bodies/equipment by verified owner, never by alpha.</summary>
internal static class CameraObstacleEvidence
{
    internal static bool CharacterOwned(DbId scene, int o, out bool ownershipUnknown)
    {
        ownershipUnknown=false;
        for (int depth=0;depth<64;depth++)
        {
            byte cls=SceneDb.HitObjClass[o];
            if ((cls&HitTest.ClassCharacter)!=0)
            {
                // Conflicting class bits do not establish a character identity.
                if ((cls&(HitTest.ClassDoor|HitTest.ClassTile|HitTest.ClassEffect))==0) return true;
                ownershipUnknown=true; return false;
            }
            DbId parent=SceneDb.ObjAttachTo[o];
            if (parent.IsNull)
            {
                // GraftRoot is a slot, not a generation-bearing owner proof.
                ownershipUnknown=DbAnim.GraftRoot(o)!=o;
                return false;
            }
            if (!SceneDb.Objects.Valid(parent) || SceneDb.ObjScene[parent.Index]!=scene)
            { ownershipUnknown=true; return false; }
            o=parent.Index;
        }
        ownershipUnknown=true; return false;
    }

    internal static ObstacleEvidence Object(int o, bool ownershipUnknown)
    {
        byte cls=SceneDb.HitObjClass[o];
        ObstacleEvidence evidence=ObstacleEvidence.None;
        if ((cls&HitTest.ClassDoor)!=0) evidence|=ObstacleEvidence.Door|ObstacleEvidence.MotionUnverified;
        if ((cls&HitTest.ClassEffect)!=0) evidence|=ObstacleEvidence.EffectModel;
        if (!SceneDb.HitObjStatic[o] || !SceneDb.ObjAttachTo[o].IsNull ||
            DbAnim.GraftRoot(o)!=o || DbAnim.IsAnimating(SceneDb.Objects.IdAt(o)))
            evidence|=ObstacleEvidence.MotionUnverified;
        if (ownershipUnknown) evidence|=ObstacleEvidence.OwnershipUnverified|ObstacleEvidence.MotionUnverified;
        float alpha=SceneDb.HitObjAlpha[o], fade=SceneDb.HitObjFadeAlpha[o];
        if (!SceneDb.ObjVisible[o] || !(alpha>=1f) || !(fade>=1f))
            evidence|=ObstacleEvidence.HiddenOrFaded;
        return evidence;
    }

    internal static ObstacleEvidence Part(int p, MeshDef mesh)
    {
        // The recipe is evidence of the renderer's classification only. Per-
        // instance overrides, late texture decode and shader discard may differ.
        ObstacleEvidence result=ObstacleEvidence.MaterialUnverified;
        int r=SceneDb.PartRecipe[p];
        if (r>=0 && r<DrawRecipe.High && ReferenceEquals(DrawRecipe.Mesh(r),mesh))
        {
            result|=(AlloyClass)DrawRecipe.Cls(r) switch
            {
                AlloyClass.Opaque=>ObstacleEvidence.OpaqueRecipe,
                AlloyClass.Cutout=>ObstacleEvidence.CutoutRecipe,
                AlloyClass.Blended=>ObstacleEvidence.BlendedRecipe,
                AlloyClass.Water=>ObstacleEvidence.Water,
                AlloyClass.Additive=>ObstacleEvidence.AdditiveRecipe,
                _=>ObstacleEvidence.None
            };
            if (DrawRecipe.WaterContent(r)) result|=ObstacleEvidence.Water;
        }
        var mtr=SceneDb.PartMtr[p];
        if (mesh.RenderHint.Equals("water",StringComparison.OrdinalIgnoreCase) ||
            mtr?.SampleFramebuffer==AlloyCensus.SampleFbWater)
            result|=ObstacleEvidence.Water;
        if (mtr!=null && (mtr.ShaderVs.Length!=0 || mtr.ShaderFs.Length!=0 || mtr.ShaderGs.Length!=0))
            result|=ObstacleEvidence.CustomShader;
        if (!(SceneDb.PartAlpha[p]>=1f)) result|=ObstacleEvidence.HiddenOrFaded;
        return result;
    }
}
#endif
