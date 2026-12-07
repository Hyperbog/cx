using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ActorMotionBoundsFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why){checks++;if(!ok)throw new InvalidOperationException("Actor motion bounds: "+why);}
        MotionCubic Constant(Vector3 p)=>new(p,p,p,p);
        var curve=new MotionCubic(new(-2,0,0),new(2,0,0),new(2,0,0),new(-2,0,0));
        Expect(ActorMotionReference.ChordReserve(curve,out double reserve)&&reserve>=3&&reserve<3.00001,"cubic overshoot");
        var rng=new Random(426);
        for(int i=0;i<100;i++)
        {
            Vector3 P()=>new(rng.Next(-20,21),rng.Next(-20,21),rng.Next(-20,21));
            var c=new MotionCubic(P(),P(),P(),P());
            Expect(ActorMotionReference.ChordReserve(c,out double r),"curve bound");
            for(int k=0;k<=32;k++)
            {
                float t=k/32f,u=1-t;
                var p=c.A*(u*u*u)+c.B*(3*u*u*t)+c.C*(3*u*t*t)+c.D*(t*t*t);
                Expect(Vector3.Distance(p,Vector3.Lerp(c.A,c.D,t))<=r+1e-4,"sample enclosed");
            }
        }
        var links=new[]{new MotionLink(Constant(new(1,0,0)),new(2)),new MotionLink(Constant(new(0,3,0)),new(.5f))};
        Expect(ActorMotionReference.ChainRadius(2,links,out double chain)&&chain>=5.5&&chain<5.50001,"hierarchy");
        Expect(ActorMotionReference.BlendRadius(new[]{2d,chain},out double blend)&&blend==chain,"common anchor blend");
        Expect(!ActorMotionReference.BlendRadius(new[]{double.NaN},out _),"invalid blend");
        Expect(!ActorMotionReference.ChainRadius(1,new[]{links[0] with { Scale=new(float.NaN) }},out _),"invalid scale");
        var world=new GeometryRevision(93,2,1);var key=new ActorPoseKey(93,2,3,1,1);
        var next=key with { Pose=2 };
        var store=new CameraSpatialStore(93,2,new(-20),new(20));
        MotionTriangle wall=new(new(0,-4,-4),new(0,4,-4),new(0,0,4));
        Expect(store.Reset(world,new[]{new SpatialTriangle(99,100,0,wall,0)},0),"world");
        var body=new ActorPartEnvelope(3,10,ActorPartRole.Body,new(-2,0,0),.1);
        var scratch=new SpatialTriangle[16];
        ActorMotionReview Run(ActorPartEnvelope a,ActorPartEnvelope b,ActorMotionBound m,int budget=1000)
            =>ActorMotionReference.Review(store,world,key,next,new[]{a},new[]{b},new[]{m},0,scratch,budget);
        Expect(ActorClearanceReference.Review(store,world,key,next,new[]{body},new[]{body},0,true,scratch,1000).Contact==ActorContact.None,"endpoints clear");
        var m=new ActorMotionBound(3,10,curve,.1);
        Expect(Run(body,body,m).Contact==ActorMotionContact.PotentialBody,"mid-curve contact");
        Expect(Run(body,body,m with { Anchor=Constant(body.Center) }).Contact==ActorMotionContact.None,"stationary clear reference");
        var item=new ActorPartEnvelope(4,11,ActorPartRole.Attachment,new(-.5f,-1.5f,0),.1);
        var finish=item with { Center=new(-.5f,1.5f,0) };
        var turn=new ActorMotionBound(4,11,Constant(new(-.5f,0,0)),1.6);
        Expect(ActorClearanceReference.Review(store,world,key,next,new[]{item},new[]{finish},0,true,scratch,1000).Contact==ActorContact.None,"rotation chord misses");
        Expect(Run(item,finish,turn).Contact==ActorMotionContact.PotentialAttachment,"rotation reserve");
        var inside=body with { Center=new(-.05f,0,0) };
        var escape=new ActorMotionBound(3,10,new(inside.Center,inside.Center,body.Center,body.Center),.1);
        Expect(Run(inside,body,escape).Contact==ActorMotionContact.PotentialBody,"reserve never escape");
        Expect(Run(body,body,m with { Part=12 }).Contact==ActorMotionContact.Unknown,"replacement");
        Expect(Run(body,body,m,1).Gaps.HasFlag(GeometryGap.Budget),"budget");
        Expect(Run(body,body,m).Gaps.HasFlag(GeometryGap.Dynamic),"not authorized");
        Console.WriteLine($"EFP_ACTOR_MOTION_BOUNDS_SELFCHECK_PASS ({checks} assertions, cubic, hierarchy, rotation reserve, no native authorization)");
    }
}
