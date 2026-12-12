using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ContactSlideFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Slide: "+why);}
        Vector3 root=new(0,.5f,1);
        ActorPartEnvelope[] expected=[new(1,10,ActorPartRole.Body,root,1)];
        var row=new ActorCompoundPart(1,10,ActorAttachmentKind.DirectBody,0,0,"probe","body",null,false,
            Matrix4x4.Identity,1,1,0,0,new(root-new Vector3(.25f),root+new Vector3(.25f),true),0);
        var sample=ActorCompoundSample.Create(1,root,expected,new[]{row},10,0)!;
        Vector3[] near=[root+new Vector3(-.1f,-.2f,-.1f),root+new Vector3(.1f,-.2f,-.1f),
            root+new Vector3(.1f,-.2f,.1f),root+new Vector3(-.1f,-.2f,.1f)];
        Expect(CameraEnvelope.TryCreate(root,near,out var camera),"camera");
        var rev=new GeometryRevision(1,2,1);
        var store=new CameraSpatialStore(1,2,new(-6,-6,-1),new(6,6,5));
        SpatialTriangle[] wall=[new(9,90,0,new(new(-5,0,0),new(5,0,0),new(5,0,4)),0),
            new(9,90,1,new(new(-5,0,0),new(5,0,4),new(-5,0,4)),0)];
        Expect(store.Reset(rev,wall,GeometryGap.Material),"world");
        var scratch=new SpatialTriangle[64];
        ContactSlideResult Run(Vector3 target,int budget=65536,ActorCompoundSample? s=null)=>
            ContactSlideReference.Review(store,rev,1,s??sample,camera,target,scratch,budget);
        var tangent=Run(root+new Vector3(2,-1,0));
        Expect(tangent.Kind==ContactSlideKind.Tangent&&tangent.End==root+2*Vector3.UnitX&&
            (tangent.RequestedContacts&CompoundContact.Direct)!=0&&tangent.Blockers!=0,"diagonal slide");
        var prefix=Run(root-Vector3.UnitY);
        Expect(prefix.Kind==ContactSlideKind.Prefix&&prefix.End.Y>.25f&&prefix.End.Y<root.Y,"inward prefix");
        Expect(Run(root+Vector3.UnitY).Kind==ContactSlideKind.Requested,"away");
        Expect(Run(root+Vector3.UnitX).Kind==ContactSlideKind.Requested,"parallel");
        Expect(Run(root+Vector3.UnitZ).Kind==ContactSlideKind.Unknown,"vertical deferred");
        Expect(Run(root+Vector3.UnitX,1).Kind==ContactSlideKind.Unknown,"budget");
        var partial=ActorCompoundSample.Create(1,root,expected,new[]{row with { Bounds=default }},10,0)!;
        Expect(Run(root+Vector3.UnitX,s:partial).Kind==ContactSlideKind.Unknown,"missing bounds");
        Expect(Run(root+10*Vector3.UnitX).Kind==ContactSlideKind.Unknown,"outside coverage");
        rev=rev with { Revision=2 };
        SpatialTriangle[] corner=[..wall,new(11,110,0,new(new(-.5f,-5,0),new(-.5f,5,0),new(-.5f,5,4)),0),
            new(11,110,1,new(new(-.5f,-5,0),new(-.5f,5,4),new(-.5f,-5,4)),0)];
        Expect(store.Reset(rev,corner,GeometryGap.Material),"corner");
        var both=Run(root+new Vector3(-1,-1,0));
        Expect(both.Kind==ContactSlideKind.Prefix&&both.End.X>-.25f&&both.End.Y>.25f,"both walls constrain");
        rev=rev with { Revision=3 };
        SpatialTriangle[] overlap=[new(9,90,0,new(new(-5,.4f,0),new(5,.4f,0),new(5,.4f,4)),0),
            new(9,90,1,new(new(-5,.4f,0),new(5,.4f,4),new(-5,.4f,4)),0)];
        Expect(store.Reset(rev,overlap,GeometryGap.Material),"overlap");
        Expect(Run(root+Vector3.UnitY).Kind==ContactSlideKind.InitialContact,"initial overlap deferred");
        store.Invalidate();
        Expect(Run(root+Vector3.UnitX).Kind==ContactSlideKind.Unknown,"stale");
        Console.WriteLine($"EFP_CONTACT_SLIDE_REFERENCE_PASS ({n} assertions, no movement authorization)");
    }
}
