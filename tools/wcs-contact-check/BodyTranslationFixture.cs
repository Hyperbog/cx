using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class BodyTranslationFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Body translation: "+why);}
        // Finite vertical plane, consistent with the authored wall portions
        // of the supplied walkmesh. Analytic fixture; no proprietary asset.
        var wall=new MotionTriangle(new(0,-4,-4),new(0,4,-4),new(0,0,4));
        var a=new Vector3(-.1f,0,0);
        const double r=.25;
        InitialContactRelief Relief(Vector3 end)=>BodyTranslationReference.Relief(a,end,r,wall);
        Expect(Relief(new(-.15f,0,0))==InitialContactRelief.Improving,"partial retreat need not exit in one step");
        Expect(Relief(new(-.15f,.1f,0))==InitialContactRelief.Improving,"diagonal retreat");
        Expect(Relief(new(-.1f,.1f,0))==InitialContactRelief.Parallel,"tangent interior");
        Expect(Relief(new(-.09f,0,0))==InitialContactRelief.Unresolved,"inward");
        Expect(Relief(new(.5f,0,0))==InitialContactRelief.Unresolved,"plane crossing");
        Expect(Relief(a)==InitialContactRelief.Unresolved,"stationary");
        Expect(Relief(new(-.15f,0,.01f))==InitialContactRelief.Unresolved,"height changes");
        Expect(BodyTranslationReference.Relief(Vector3.Zero,new(-.1f,0,0),r,wall)==InitialContactRelief.Unresolved,"unknown side");
        Expect(BodyTranslationReference.Relief(new(-.1f,8,0),new(-.2f,8,0),r,wall)==InitialContactRelief.Improving,"normal finite edge retreat");
        Expect(BodyTranslationReference.Relief(new(-.1f,8,0),new(-.2f,7.9f,0),r,wall)==InitialContactRelief.Unresolved,"diagonal outside interior");
        var floor=new MotionTriangle(new(-4,-4,0),new(4,-4,0),new(0,4,0));
        Expect(BodyTranslationReference.Relief(a,new(-.15f,0,0),r,floor)==InitialContactRelief.Unresolved,"floor not wall relief");
        var rev=new GeometryRevision(61,2,1);
        var store=new CameraSpatialStore(61,2,new(-10),new(10));
        Expect(store.Reset(rev,new[]{new SpatialTriangle(99,100,0,wall,0)},0),"world");
        var scratch=new SpatialTriangle[16];
        ChordPart P(uint owner,uint part,ChordPartRole role,Vector3 center)
            =>new(new(owner,part,role==ChordPartRole.Body?ActorPartRole.Body:ActorPartRole.Attachment,center,r),role);
        ChordReview Run(Vector3 from,Vector3 to,ChordPart[] parts,int budget=10000)
            =>ChordReference.Review(store,rev,3,new(from,to),parts,0,scratch,budget);
        var end=new Vector3(-.15f,0,0);
        var sample=Run(a,end,new[]{P(3,10,ChordPartRole.Body,end)});
        Expect(sample.Contact==ChordContact.BodyInitial&&sample.Body.Disposition==BodyTranslationDisposition.ImprovingInitialContact&&sample.Body.InitialContacts==1&&sample.Body.ReliefContacts==1,"partial retreat on integrated chord");
        var tangent=new Vector3(-.1f,.1f,0);
        Expect(Run(a,tangent,new[]{P(3,10,ChordPartRole.Body,tangent)}).Body.Disposition==BodyTranslationDisposition.ParallelInitialContact,"parallel on chord");
        var into=new Vector3(-.05f,0,0);
        Expect(Run(a,into,new[]{P(3,10,ChordPartRole.Body,into)}).Body.Disposition==BodyTranslationDisposition.UnresolvedInitialContact,"inward on chord");
        var crossing=Run(new(-1,0,0),new(1,0,0),new[]{P(3,10,ChordPartRole.Body,new(1,0,0))});
        Expect(crossing.Body.Disposition==BodyTranslationDisposition.PotentialNewImpact,"new impact dominates");
        var attached=Run(a,end,new[]{P(3,10,ChordPartRole.Body,new(-2,0,0)),P(4,11,ChordPartRole.Rider,end)});
        Expect(attached.Contact==ChordContact.RiderInitial&&attached.Body.Disposition==BodyTranslationDisposition.NoSampleContact,"rider does not stop body response");
        var mixed=Run(a,end,new[]{P(3,10,ChordPartRole.Body,end),P(3,11,ChordPartRole.Body,new(.05f,0,0))});
        Expect(mixed.Body.Disposition==BodyTranslationDisposition.UnresolvedInitialContact&&mixed.Body.InitialContacts==2&&mixed.Body.ReliefContacts==1,"opposing contact defeats partial retreat");
        Expect(Run(a,end,new[]{P(3,10,ChordPartRole.Body,end)},1).Body.Disposition==BodyTranslationDisposition.Unknown,"partial results discarded");
        Expect(sample.Gaps!=0&&ActorRuntimeEligibility.HardBlockers!=0,"no native permit");
        // Every step remains monotonic without a full exit, while a later
        // clear segment naturally has no sampled initial contact.
        float x=-.1f;
        for(int i=0;i<5;i++)
        {
            float next=x-.02f;
            var review=Run(new(x,0,0),new(next,0,0),new[]{P(3,10,ChordPartRole.Body,new(next,0,0))});
            Expect(review.Body.Disposition==BodyTranslationDisposition.ImprovingInitialContact,"incremental retreat");
            x=next;
        }
        Console.WriteLine($"EFP_BODY_TRANSLATION_SELFCHECK_PASS ({n} assertions, finite wall partial relief, separate body/equipment response, no native authorization)");
    }
}
