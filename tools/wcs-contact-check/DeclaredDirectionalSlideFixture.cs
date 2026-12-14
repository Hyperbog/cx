using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class DeclaredDirectionalSlideFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Directional slide: "+why);}
        var scope=new DeclaredFiniteScope(new(72,8,1),3,10,20);
        Vector3 root=new(0,.5f,1);
        var box=new SampleBodyBox(root-new Vector3(.25f),root+new Vector3(.25f),true);
        var body=new DeclaredFinitePart(scope,1,3,FinitePartRole.Body,box,box,0);
        DeclaredFiniteFace Face(uint id,MotionTriangle t)=>new(scope,id,99,FiniteFaceRole.BarrierCandidate,t,t,0);
        var wall=Face(1,new(new(-5,0,-2),new(5,0,-2),new(0,0,5)));
        var corner=Face(2,new(new(-.5f,-5,-2),new(-.5f,5,-2),new(-.5f,0,5)));
        DeclaredSlideResult Run(Vector3 delta,DeclaredFiniteFace[]? f=null,DeclaredFinitePart[]? p=null,int budget=100000)
            =>DeclaredDirectionalSlideReference.Review(scope,root,root+delta,p??new[]{body},f??new[]{wall},0,budget);
        var r=Run(new(2,-1,0));
        Expect(r.Kind==DeclaredSlideKind.ApproachSlide&&r.Via.Y>.25f&&r.End.Y==r.Via.Y&&
            r.End.X==2&&(r.Selected&FiniteContactRole.BodyBarrier)==0,"approach then tangent");
        Expect(Vector3.Distance(root,r.Via)+Vector3.Distance(r.Via,r.End)<=MathF.Sqrt(5),"length budget");
        r=Run(new(0,-1,0));
        Expect(r.Kind==DeclaredSlideKind.Prefix&&r.End.Y>.25f&&r.End.Y<root.Y,"head-on prefix");
        Expect(Run(Vector3.UnitY).Kind==DeclaredSlideKind.Requested,"outward");
        Expect(Run(Vector3.UnitX).Kind==DeclaredSlideKind.Requested,"parallel");
        r=Run(new(-1,-1,0),new[]{wall,corner});
        Expect(r.Kind==DeclaredSlideKind.Prefix&&r.End.X>-.25f&&r.End.Y>.25f,"two simultaneous barriers");
        var beyond=Face(1,new(new(4,0,0),new(5,0,0),new(4.5f,0,2)));
        Expect(Run(-Vector3.UnitY,new[]{beyond}).Kind==DeclaredSlideKind.Requested,"finite edge");
        var overlap=Face(1,new(new(-5,.4f,-2),new(5,.4f,-2),new(0,.4f,5)));
        r=Run(Vector3.UnitY,new[]{overlap});
        Expect(r.Kind==DeclaredSlideKind.InitialContact&&r.End==root,"defer existing overlap");
        var floor=Face(2,new(new(-5,-5,.75f),new(5,-5,.75f),new(0,5,.75f))) with { Role=FiniteFaceRole.SupportCandidate };
        r=Run(Vector3.UnitX,new[]{wall,floor});
        Expect(r.Kind==DeclaredSlideKind.Requested&&(r.Selected&FiniteContactRole.BodySupport)!=0,"support reported separately");
        var equipmentBox=new SampleBodyBox(new(-.1f,-.1f,1),new(.1f,.1f,1.2f),true);
        var equipment=new DeclaredFinitePart(scope,2,4,FinitePartRole.Equipment,equipmentBox,equipmentBox,0);
        r=Run(Vector3.UnitX,p:new[]{body,equipment});
        Expect(r.Kind==DeclaredSlideKind.Requested&&(r.Selected&FiniteContactRole.EquipmentBarrier)!=0,"equipment report not body veto");
        Expect(Run(Vector3.UnitZ).Kind==DeclaredSlideKind.Unknown,"vertical unsupported");
        Expect(Run(Vector3.UnitX,p:new[]{body with {VertexReserve=.1}}).Kind==DeclaredSlideKind.Unknown,"animated interval refused");
        Expect(Run(Vector3.UnitX,new[]{wall with {VertexReserve=.1}}).Kind==DeclaredSlideKind.Unknown,"moving obstacle refused");
        Expect(Run(Vector3.UnitX,new[]{wall with {Role=FiniteFaceRole.SupportCandidate}}).Kind==DeclaredSlideKind.Unknown,"nonhorizontal support refused");
        Expect(Run(Vector3.UnitX,p:new[]{equipment}).Kind==DeclaredSlideKind.Unknown,"no body inventory");
        Expect(Run(Vector3.UnitX,budget:1).Kind==DeclaredSlideKind.Unknown,"budget");
        r=Run(new(2,-1,0),budget:500);
        Expect(r.Kind==DeclaredSlideKind.Unknown&&r.End==root&&r.Via==root&&r.Selected==0,"no partial verdict on later budget failure");
        Expect(Run(Vector3.UnitX,new[]{wall with {Scope=scope with {To=21}}}).Kind==DeclaredSlideKind.Unknown,"stale scope");
        Console.WriteLine($"EFP_DECLARED_DIRECTIONAL_SLIDE_PASS ({n} assertions, fixed-pose reference only)");
    }
}
