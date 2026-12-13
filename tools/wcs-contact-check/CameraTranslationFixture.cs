using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraTranslationFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Camera translation: "+why);}
        Vector3 eye=new(0,.5f,1);
        Vector3[] near=[eye+new Vector3(-.125f,-.25f,-.125f),eye+new Vector3(.125f,-.25f,-.125f),
            eye+new Vector3(.125f,-.25f,.125f),eye+new Vector3(-.125f,-.25f,.125f)];
        Expect(CameraEnvelope.TryCreate(eye,near,out var camera),"projection");
        var rev=new GeometryRevision(1,2,1);
        var store=new CameraSpatialStore(1,2,new(-8,-8,-2),new(8,8,6));
        SpatialTriangle wall=new(9,90,0,new(new(-5,0,-1),new(5,0,-1),new(0,0,5)),0);
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Material),"world");
        var scratch=new SpatialTriangle[64];
        CameraTranslationResult Run(Vector3 d,float skin=0,int budget=65536,CameraEnvelope? c=null)=>
            CameraTranslationReference.Review(store,rev,c??camera,d,skin,scratch,budget);
        var clear=Run(Vector3.Zero);
        Expect(clear.Kind==CameraTranslationKind.Requested&&clear.Gaps!=0&&clear.Blockers!=0,"stationary not permit");
        var slide=Run(new(2,-1,0));
        Expect(slide.Kind==CameraTranslationKind.Tangent&&slide.Delta==2*Vector3.UnitX&&
            slide.RequestedContact==EnvelopeContact.Impact,"tangent");
        var prefix=Run(-Vector3.UnitY);
        Expect(prefix.Kind==CameraTranslationKind.Prefix&&prefix.Delta.Y>-.25f&&prefix.Delta.Y<-.2f,"close prefix");
        Expect(Run(prefix.Delta).Kind==CameraTranslationKind.Requested,"prefix separately clear");
        Expect(camera.TryTranslate(-Vector3.UnitY,out var beyond)&&Run(Vector3.Zero,c:beyond).Kind==
            CameraTranslationKind.Requested&&prefix.RequestedContact==EnvelopeContact.Impact,"thin crossing clear endpoints");
        Expect(Run(-.25f*Vector3.UnitY).RequestedContact==EnvelopeContact.Impact,"near plane contact before eye");
        Expect(Run(-.22f*Vector3.UnitY).Kind==CameraTranslationKind.Requested&&
            Run(-.22f*Vector3.UnitY,.05f).Kind==CameraTranslationKind.Prefix,"declared skin");
        Expect(Run(Vector3.UnitY).Kind==CameraTranslationKind.Requested,"retreat from clear");
        Expect(Run(Vector3.UnitZ).Kind==CameraTranslationKind.Requested,"vertical fixed translation");
        Expect(camera.TryTranslate(new(5.5f,0,0),out var edge)&&Run(-Vector3.UnitY,c:edge).Kind==
            CameraTranslationKind.Requested,"finite wall edge");
        Expect(camera.TryTranslate(new(0,-.375f,0),out var overlap)&&
            Run(Vector3.UnitY,c:overlap).Kind==CameraTranslationKind.InitialContact,"initial overlap not permit");
        Expect(Run(Vector3.UnitX,budget:1).Kind==CameraTranslationKind.Unknown,"work budget");
        Expect(Run(20*Vector3.UnitX).Kind==CameraTranslationKind.Unknown,"coverage");
        Expect(Run(Vector3.UnitX,float.NaN).Kind==CameraTranslationKind.Unknown,"invalid skin");
        Expect(Run(Vector3.UnitX,c:default(CameraEnvelope)).Kind==CameraTranslationKind.Unknown,"invalid pyramid");
        rev=rev with { Revision=2 };
        SpatialTriangle corner=new(11,110,0,new(new(-.5f,-5,-1),new(-.5f,5,-1),new(-.5f,0,5)),0);
        Expect(store.Reset(rev,new[]{wall,corner},GeometryGap.Material),"corner world");
        var both=Run(new(-1,-1,0));
        Expect(both.Kind==CameraTranslationKind.Prefix&&both.Delta.X>-.375f&&both.Delta.Y>-.25f,"both contacts");
        rev=rev with { Revision=3 };
        Expect(store.Reset(rev,new[]{wall},GeometryGap.DrawBounds),"incomplete world");
        Expect(Run(Vector3.UnitX).Kind==CameraTranslationKind.Unknown,"missing draw bounds");
        store.Invalidate();
        Expect(Run(Vector3.UnitX).Kind==CameraTranslationKind.Unknown,"stale");
        Console.WriteLine($"EFP_CAMERA_TRANSLATION_REFERENCE_PASS ({n} assertions, fixed pyramid, no authorization)");
    }
}
