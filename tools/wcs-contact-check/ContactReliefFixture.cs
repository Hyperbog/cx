using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ContactReliefFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Relief: "+why);}
        Vector3 root=new(0,.125f,1);
        ActorPartEnvelope[] expected=[new(1,10,ActorPartRole.Body,root,1)];
        var row=new ActorCompoundPart(1,10,ActorAttachmentKind.DirectBody,0,0,"probe","body",null,false,
            Matrix4x4.Identity,1,1,0,0,new(root-new Vector3(.25f),root+new Vector3(.25f),true),0);
        var sample=ActorCompoundSample.Create(1,root,expected,new[]{row},10,0)!;
        Vector3[] near=[root+new Vector3(-.125f,-.25f,-.125f),root+new Vector3(.125f,-.25f,-.125f),
            root+new Vector3(.125f,-.25f,.125f),root+new Vector3(-.125f,-.25f,.125f)];
        Expect(CameraEnvelope.TryCreate(root,near,out var camera),"camera");
        var rev=new GeometryRevision(1,2,1);
        var store=new CameraSpatialStore(1,2,new(-6,-6,-1),new(6,6,5));
        // One finite triangle covers every initial pair in these probes.
        SpatialTriangle wall=new(9,90,0,new(new(-5,0,-1),new(5,0,-1),new(0,0,5)),0);
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Material),"world");
        var scratch=new SpatialTriangle[64];var witness=root+Vector3.UnitY;
        ContactReliefResult Run(Vector3 target,Vector3? clear,int budget=65536,ActorCompoundSample? s=null)=>
            ContactReliefReference.Review(store,rev,1,s??sample,camera,clear,target,scratch,budget);
        var retreat=Run(root+Vector3.UnitY,witness);
        Expect(retreat.Kind==ContactReliefKind.Improving&&retreat.Improving==2&&
            retreat.Initial==2&&retreat.End==root+Vector3.UnitY&&retreat.Blockers!=0,"both shapes retreat");
        Expect(Run(root+new Vector3(0,.0625f,0),witness).Kind==ContactReliefKind.Improving,"partial retreat");
        Expect(Run(root-Vector3.UnitY,witness).Kind==ContactReliefKind.Inward,"inward");
        Expect(Run(root+Vector3.UnitX,witness).Kind==ContactReliefKind.PlaneTangent,"plane tangent only");
        Expect(Run(root+Vector3.UnitY,null).Kind==ContactReliefKind.Unknown,"no witness");
        Expect(Run(root+Vector3.UnitY,root).Kind==ContactReliefKind.Unknown,"overlapping witness");
        Expect(Run(root-Vector3.UnitY,root-Vector3.UnitY).Kind==ContactReliefKind.Improving,"declared opposite side not history");
        Expect(Run(root+Vector3.UnitY,witness,1).Kind==ContactReliefKind.Unknown,"budget");
        Expect(Run(root+Vector3.UnitZ,witness).Kind==ContactReliefKind.Unknown,"vertical movement");
        var partial=ActorCompoundSample.Create(1,root,expected,new[]{row with { Bounds=default }},10,0)!;
        Expect(Run(root+Vector3.UnitY,witness,s:partial).Kind==ContactReliefKind.Unknown,"missing bound");
        rev=rev with { Revision=2 };
        SpatialTriangle other=new(11,110,0,new(new(-5,.75f,-1),new(5,.75f,-1),new(0,.75f,5)),0);
        Expect(store.Reset(rev,new[]{wall,other},GeometryGap.Material),"new obstacle");
        Expect(Run(root+Vector3.UnitY,witness).Kind==ContactReliefKind.NewImpact,"new contact veto");
        rev=rev with { Revision=3 };
        SpatialTriangle corner=new(12,120,0,new(new(0,-5,-1),new(0,5,-1),new(0,0,5)),0);
        Expect(store.Reset(rev,new[]{wall,corner},GeometryGap.Material),"corner");
        Expect(Run(root+new Vector3(-1,1,0),root+new Vector3(1,1,0)).Kind==ContactReliefKind.Inward,"opposed contact veto");
        Expect(Run(root+new Vector3(1,1,0),root+new Vector3(1,1,0)).Kind==ContactReliefKind.Improving,"both planes improve");
        rev=rev with { Revision=4 };
        SpatialTriangle slope=new(13,130,0,new(new(-5,-5,-1),new(5,5,-1),new(0,0,5)),0);
        Expect(store.Reset(rev,new[]{slope},GeometryGap.Material),"noncoordinate face");
        Expect(Run(root+Vector3.UnitY,witness).Kind==ContactReliefKind.Unknown,"unsupported face");
        store.Invalidate();
        Expect(Run(root+Vector3.UnitY,witness).Kind==ContactReliefKind.Unknown,"stale");
        Console.WriteLine($"EFP_CONTACT_RELIEF_REFERENCE_PASS ({n} assertions, declared plane witness only)");
    }
}
