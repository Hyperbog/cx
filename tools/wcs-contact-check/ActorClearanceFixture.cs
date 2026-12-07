using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ActorClearanceFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why)
        {checks++;if(!ok)throw new InvalidOperationException("Actor clearance: "+why);}
        var world=new GeometryRevision(71,2,1);var a=new ActorPoseKey(71,2,3,4,1);var b=a with { Pose=2 };
        MotionTriangle wall=new(new(0,-4,-4),new(0,4,-4),new(0,0,4));
        var store=new CameraSpatialStore(world.Session,world.Scene,new(-20),new(20));
        Expect(store.Reset(world,new[]{new SpatialTriangle(99,100,0,wall,0)},0),"wall");
        var scratch=new SpatialTriangle[16];
        ActorPartEnvelope Part(uint id,ActorPartRole role,float x,double r=.25)
            =>new(role==ActorPartRole.Body?3u:4u,id,role,new(x,0,0),r);
        ActorClearanceReview Run(ActorPartEnvelope[] s,ActorPartEnvelope[] e,bool linear=true,int budget=1000)
            =>ActorClearanceReference.Review(store,world,a,b,s,e,0,linear,scratch,budget);
        var body=Part(10,ActorPartRole.Body,-2);var equip=Part(11,ActorPartRole.Attachment,-1);
        Expect(Run(new[]{body,equip},new[]{body,equip with { Center=Vector3.UnitX }}).Contact==ActorContact.AttachmentImpact,"equipment only");
        Expect(Run(new[]{body,equip},new[]{body with { Center=Vector3.UnitX },equip}).Contact==ActorContact.BodyImpact,"body only");
        var inside=Part(10,ActorPartRole.Body,-.1f);
        Expect(Run(new[]{inside},new[]{body}).Contact==ActorContact.EscapeReference,"normal escape");
        Expect(Run(new[]{inside},new[]{inside with { Center=new(.1f,0,0) }}).Contact==ActorContact.BodyInitial,"crossing not escape");
        Expect(Run(new[]{inside},new[]{inside with { Center=new(-2,1,0) }}).Contact==ActorContact.EscapeReference,"diagonal outward escape");
        Expect(Run(new[]{inside},new[]{inside with { Center=new(-.1f,1,0) }}).Contact==ActorContact.BodyInitial,"pure tangent unresolved");
        Expect(Run(new[]{inside},new[]{inside}).Contact==ActorContact.BodyInitial,"stuck contact");
        Expect(Run(new[]{body},new[]{body}).Contact==ActorContact.None,"no observed contact");
        Expect(Run(new[]{body},new[]{body},false).Contact==ActorContact.Unknown,"nonlinear unverified");
        Expect(Run(new[]{body},new[]{body with { Part=12 }}).Contact==ActorContact.Unknown,"replaced part");
        Expect(Run(new[]{body,body},new[]{body,body}).Contact==ActorContact.Unknown,"duplicate part");
        Expect(Run(new[]{body},new[]{body},true,1).Contact==ActorContact.Unknown,"budget");
        Expect(Run(new[]{body},new[]{body}).Gaps.HasFlag(GeometryGap.Dynamic),"not authorized");
        Expect(ActorClearanceReference.Envelope(3,10,ActorPartRole.Body,new(-1,-2,-3),new(1,2,3),out var e)&&
            e.Radius>=Math.Sqrt(14),"outer sphere");
        Console.WriteLine($"EFP_ACTOR_CLEARANCE_SELFCHECK_PASS ({checks} assertions, body, attachment, restricted escape, no authorization)");
    }
}
