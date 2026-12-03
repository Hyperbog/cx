using System;
using CX.Services.WorldCollision;

internal static class CameraMaterialFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Material contract: "+label);
        }
        // Exact columns from the supplied original surfacemat.2da, not
        // runtime defaults. IDs: Obscuring 2, Stone 4, Nonwalk 7,
        // Transparent 8, Water 6, Door 18, Trigger 30.
        var rows=new[]{(2,0,0,1,0),(4,1,1,1,0),(7,0,1,1,0),
            (8,0,1,0,0),(6,1,1,1,1),(18,1,1,0,0),(30,1,1,0,0)};
        foreach(var (id,w,c,l,a) in rows)
        {
            var s=WalkSurfaceEvidence.Read(w,c,l,a);
            Expect(s.Walk==(w==1?SurfaceField.Yes:SurfaceField.No),"walk "+id);
            Expect(s.WalkCheck==(c==1?SurfaceField.Yes:SurfaceField.No),"check "+id);
            Expect(s.LineOfSight==(l==1?SurfaceField.Yes:SurfaceField.No),"sight "+id);
            Expect(s.IsWater==(a==1?SurfaceField.Yes:SurfaceField.No),"water "+id);
        }
        Expect(WalkSurfaceEvidence.Read(null,-1,2,null)==default,"unknown columns");
        Expect(WalkSurfaceEvidence.Read(0,1,null,0).LineOfSight==SurfaceField.Unknown,
            "partial data stays partial");
        Expect(WalkSurfaceEvidence.Read(1,0,0,0).Walk==SurfaceField.Yes,"custom row retained");
        // Supplied doortypes.2da: Generic 0 unknown; TCN rows 36,37,56.
        Expect(DoorDefinitionEvidence.Read(null,null)==default,"generic door unknown");
        Expect(DoorDefinitionEvidence.Read(0,1)==new DoorDefinitionEvidence(SurfaceField.No,SurfaceField.Yes),
            "visible non-sight-blocking door");
        Expect(DoorDefinitionEvidence.Read(1,1).BlockSight==SurfaceField.Yes,"sight-blocking door");
        Expect(DoorDefinitionEvidence.Read(0,0).VisibleModel==SurfaceField.No,"invisible breach");
        foreach(var e in Enum.GetValues<ObstacleEvidence>())
        {
            var r=CameraMaterialContract.Review(true,false,3,true,e);
            Expect(r.Role==ObstacleMeshRole.DrawCandidate,"retain "+e);
            Expect((r.Gaps&GeometryGap.Material)!=0,"unverified "+e);
            Expect((r.Evidence&e)==e && (r.Evidence&ObstacleEvidence.MaterialUnverified)!=0,
                "preserve observation "+e);
        }
        var mixed=CameraMaterialContract.Review(true,false,6,true,
            ObstacleEvidence.Door|ObstacleEvidence.HiddenOrFaded|ObstacleEvidence.OwnershipUnverified|
            ObstacleEvidence.CutoutRecipe|ObstacleEvidence.Water);
        Expect(mixed.Role==ObstacleMeshRole.DrawCandidate,"mixed evidence retained");
        Expect((mixed.Gaps&(GeometryGap.Material|GeometryGap.Dynamic|GeometryGap.SceneInventory))==
            (GeometryGap.Material|GeometryGap.Dynamic|GeometryGap.SceneInventory),"mixed gaps");
        var walk=CameraMaterialContract.Review(false,true,207,false,0);
        Expect(walk.Role==ObstacleMeshRole.SeparateWalkmesh && walk.Gaps!=0,"69 walkmesh faces");
        Expect(CameraMaterialContract.Review(false,false,0,true,0).Role==
            ObstacleMeshRole.NonDrawUnresolved,"nonrender is not free space");
        Expect(CameraMaterialContract.Review(true,false,0,true,0).Gaps.HasFlag(GeometryGap.DrawBounds),
            "missing draw geometry");
        Expect(CameraMaterialContract.Review(true,true,3,true,0).Gaps.HasFlag(GeometryGap.Malformed),
            "contradictory mesh");
        Expect(CameraMaterialContract.Review(true,false,-1,true,0).Gaps.HasFlag(GeometryGap.Malformed),
            "invalid index count");
        Expect(CameraMaterialContract.Review(true,false,4,true,0).Gaps.HasFlag(GeometryGap.Malformed),
            "partial triangle");
        Expect(CameraMaterialContract.Review(true,false,3,false,0).Role==
            ObstacleMeshRole.DynamicUnresolved,"nonrigid");
        Expect(CameraMaterialContract.Review(true,false,3,true,(ObstacleEvidence)(1<<30)).Gaps!=0,
            "unknown flags never certify");
        Console.WriteLine($"EFP_MATERIAL_CLASSIFICATION_SELFCHECK_PASS ({checks} assertions)");
    }
}
