using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ActorPolicyFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why){checks++;if(!ok)throw new InvalidOperationException("Actor policy: "+why);}
        Span<uint> table=stackalloc uint[512];table.Clear();int work=0;
        for(uint i=1;i<=256;i++)Expect(ActorIdentityTable.Probe(table,(i<<20)|7,true,ref work,200000)==0,"generation insert");
        for(uint i=1;i<=256;i++)Expect(ActorIdentityTable.Probe(table,(i<<20)|7,false,ref work,200000)==1,"generation lookup");
        Expect(ActorIdentityTable.Probe(table,(257u<<20)|7,false,ref work,200000)==0,"distinct generation");
        Expect(ActorIdentityTable.Probe(table,7,false,ref work,work)==-1,"budget");
        var world=new GeometryRevision(91,2,1);
        var a=new ActorPoseKey(91,2,3,4,1);var b=a with { Pose=2 };
        var store=new CameraSpatialStore(91,2,new(-20),new(20));
        MotionTriangle x=new(new(0,-4,-4),new(0,4,-4),new(0,0,4));
        MotionTriangle y=new(new(-4,0,-4),new(4,0,-4),new(0,0,4));
        SpatialTriangle Item(uint o,MotionTriangle t)=>new(o,o+100,0,t,0);
        Expect(store.Reset(world,new[]{Item(99,x),Item(100,y)},0),"corner");
        var start=new[]{new ActorPartEnvelope(3,10,ActorPartRole.Body,new(-.1f,-.1f,0),.25)};
        var finish=new[]{start[0] with { Center=new(-2,-2,0) }};
        var scratch=new SpatialTriangle[16];
        ActorClearanceReview Run()=>ActorClearanceReference.Review(store,world,a,b,start,finish,0,true,scratch,10000);
        Expect(Run().Contact==ActorContact.EscapeReference,"two outward faces");
        finish[0]=start[0] with { Center=new(-2,2,0) };
        Expect(Run().Contact==ActorContact.BodyInitial,"opposing face");
        finish[0]=start[0] with { Center=new(-2,-2,0),Radius=.3 };
        Expect(Run().Contact==ActorContact.BodyInitial,"radius change");
        // Attached object in another part's candidate set must refuse, even
        // if its full handle is different from the direct body's identity.
        world=world with { Revision=2 };
        Expect(store.Reset(world,new[]{Item(4,x)},0),"misplaced attachment");
        start=new[]{start[0],new ActorPartEnvelope(4,11,ActorPartRole.Attachment,new(-5,-5,0),.25)};
        finish=new[]{start[0] with { Center=new(-2,-2,0) },start[1]};
        Expect(Run().Contact==ActorContact.Unknown,"own attachment");
        Expect(ActorEscapeProjection.Interior(new(0,0,0),x,1,2),"interior");
        Expect(!ActorEscapeProjection.Interior(x.A,x,1,2),"edge refuses");
        Console.WriteLine($"EFP_ACTOR_POLICY_SELFCHECK_PASS ({checks} assertions, full handles, corner escape, no native authorization)");
    }
}
