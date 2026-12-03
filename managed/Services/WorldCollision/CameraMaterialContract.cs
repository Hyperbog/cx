#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

[Flags]
internal enum ObstacleEvidence
{
    None=0, Door=1, MotionUnverified=2, OwnershipUnverified=4,
    MaterialUnverified=8, OpaqueRecipe=16, CutoutRecipe=32, BlendedRecipe=64,
    Water=128, AdditiveRecipe=256, HiddenOrFaded=512, EffectModel=1024,
    CustomShader=2048, AuthoredFade=4096, TransparencyHint=8192,
    RecipeUnverified=16384
}

// Independent observations of the active resource columns. Missing, malformed
// and overridden values must not be replaced with a stock ID allowlist.
internal enum SurfaceField { Unknown, No, Yes }

internal readonly record struct WalkSurfaceEvidence(SurfaceField Walk,
    SurfaceField WalkCheck,SurfaceField LineOfSight,SurfaceField IsWater)
{
    internal static WalkSurfaceEvidence Read(int? walk,int? check,int? sight,int? water)
        => new(ReadField(walk),ReadField(check),ReadField(sight),ReadField(water));

    internal static SurfaceField ReadField(int? v) => v switch
    {
        0=>SurfaceField.No, 1=>SurfaceField.Yes, _=>SurfaceField.Unknown
    };
}

// Door definition metadata, not door state or a geometric opening.
internal readonly record struct DoorDefinitionEvidence(SurfaceField BlockSight,SurfaceField VisibleModel)
{
    internal static DoorDefinitionEvidence Read(int? sight,int? visible)
        => new(WalkSurfaceEvidence.ReadField(sight),WalkSurfaceEvidence.ReadField(visible));
}

internal enum ObstacleMeshRole
{
    Unresolved, DrawCandidate, SeparateWalkmesh, NonDrawUnresolved, DynamicUnresolved
}

internal readonly record struct ObstacleMeshReview(ObstacleMeshRole Role,GeometryGap Gaps,
    ObstacleEvidence Evidence);

internal static class CameraMaterialContract
{
    // Rendering is not physical semantics. No alpha, blend, tilefade,
    // texture name, water, door metadata or walk surface bit grants passage.
    // Non-draw and walkmesh records have a separate inventory obligation.
    internal static ObstacleMeshReview Review(bool render,bool walkmesh,int indices,
        bool rigidTriMesh,ObstacleEvidence evidence)
    {
        evidence|=ObstacleEvidence.MaterialUnverified;
        var gaps=GeometryGap.Material;
        if ((evidence&(ObstacleEvidence.MotionUnverified|ObstacleEvidence.Door))!=0)
            gaps|=GeometryGap.Dynamic;
        if ((evidence&ObstacleEvidence.OwnershipUnverified)!=0)
            gaps|=GeometryGap.SceneInventory;
        if (indices<0 || (walkmesh && render))
            return new(ObstacleMeshRole.Unresolved,gaps|GeometryGap.Malformed,evidence);
        if (walkmesh)
            return new(ObstacleMeshRole.SeparateWalkmesh,gaps,evidence);
        if (!render)
            return new(ObstacleMeshRole.NonDrawUnresolved,gaps,evidence);
        if (indices==0)
            return new(ObstacleMeshRole.Unresolved,gaps|GeometryGap.DrawBounds,evidence);
        if (indices%3!=0) gaps|=GeometryGap.Malformed;
        if (!rigidTriMesh)
            return new(ObstacleMeshRole.DynamicUnresolved,gaps|GeometryGap.Dynamic,evidence);
        return new(ObstacleMeshRole.DrawCandidate,gaps,evidence);
    }
}
#endif
