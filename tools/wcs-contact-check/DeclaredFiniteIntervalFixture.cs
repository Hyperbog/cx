using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class DeclaredFiniteIntervalFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string label){n++;if(!ok)throw new InvalidOperationException("Finite interval: "+label);}
        var scope=new DeclaredFiniteScope(new(71,8,1),3,10,20);
        MotionTriangle Wall(float x)=>new(new(x,-2,-2),new(x,2,-2),new(x,0,2));
        SampleBodyBox Box(float x,float y=0,float z=0)=>new(new(x-.1f,y-.1f,z-.1f),new(x+.1f,y+.1f,z+.1f),true);
        DeclaredFinitePart Part(uint id,uint owner,FinitePartRole role,float a,float b,double? reserve=0)
            =>new(scope,id,owner,role,Box(a),Box(b),reserve);
        var wall=new DeclaredFiniteFace(scope,1,99,FiniteFaceRole.BarrierCandidate,Wall(0),Wall(0),0);
        var crossing=Part(1,3,FinitePartRole.Body,-1,1);
        var still=Part(1,3,FinitePartRole.Body,1,1);
        FiniteIntervalResult Run(DeclaredFinitePart[] p,DeclaredFiniteFace[] f,int budget=10000,GeometryGap gaps=0)
            =>DeclaredFiniteIntervalReference.Review(scope,p,f,gaps,budget);
        var r=Run(new[]{crossing},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.PotentialContact&&r.Start==0&&r.End==0&&
            r.Swept==FiniteContactRole.BodyBarrier,"interior crossing with separated endpoints");
        r=Run(new[]{still},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.NoCandidateContact&&r.Gaps!=0&&r.Swept==0,"declared clear, hard gaps retained");
        var overlap=Part(1,3,FinitePartRole.Body,0,1);
        r=Run(new[]{overlap},new[]{wall});
        Expect(r.Start==FiniteContactRole.BodyBarrier&&r.End==0&&r.Swept==r.Start,"initial overlap is not escape");
        r=Run(new[]{still with { VertexReserve=1d }},new[]{wall});
        Expect(r.Start==0&&r.End==0&&r.Swept==FiniteContactRole.BodyBarrier,"curved body interval");
        var narrow=new SampleBodyBox(new(-.4f,-.1f,-1),new(-.2f,.1f,1),true);
        r=Run(new[]{still with {Start=narrow,End=narrow}},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.NoCandidateContact,"static shape tighter than circumsphere");
        r=Run(new[]{crossing with {Start=Box(-1,4),End=Box(1,4)}},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.NoCandidateContact,"finite edge");
        r=Run(new[]{crossing with {Start=Box(-1,0,4),End=Box(1,0,4)}},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.NoCandidateContact,"finite height");
        var equipment=Part(2,4,FinitePartRole.Equipment,-1,1);
        var view=Part(3,3,FinitePartRole.View,-1,1);
        r=Run(new[]{still,equipment,view},new[]{wall,wall with { Id=2,Role=FiniteFaceRole.SupportCandidate }});
        Expect(r.Swept==(FiniteContactRole.EquipmentBarrier|FiniteContactRole.ViewBarrier|
            FiniteContactRole.EquipmentSupport|FiniteContactRole.ViewSupport)&&r.Pairs==6,"role separation");
        var moving=wall with { Start=Wall(-1),End=Wall(1) };
        r=Run(new[]{Part(1,3,FinitePartRole.Body,0,0)},new[]{moving});
        Expect(r.Start==0&&r.End==0&&r.Swept==FiniteContactRole.BodyBarrier,"dynamic crossing");
        r=Run(new[]{Part(1,3,FinitePartRole.Body,0,2)},new[]{wall with {Start=Wall(1),End=Wall(3)}});
        Expect(r.Kind==FiniteIntervalKind.NoCandidateContact,"relative common motion");
        r=Run(new[]{still},new[]{wall with { VertexReserve=1d }});
        Expect(r.Start==0&&r.End==0&&r.Swept==FiniteContactRole.BodyBarrier,"curved obstacle");
        Expect(Run(new[]{still with { VertexReserve=null }},new[]{wall}).Kind==FiniteIntervalKind.Unknown,"missing pose interval");
        Expect(Run(new[]{still},new[]{wall with { VertexReserve=null }}).Kind==FiniteIntervalKind.Unknown,"missing obstacle interval");
        Expect(Run(new[]{still},new[]{wall with { Scope=scope with { To=21 } }}).Kind==FiniteIntervalKind.Unknown,"mismatched time");
        Expect(Run(new[]{still,still},new[]{wall}).Kind==FiniteIntervalKind.Unknown,"duplicate part");
        Expect(Run(new[]{still},new[]{wall,wall}).Kind==FiniteIntervalKind.Unknown,"duplicate face");
        Expect(Run(new[]{still},new[]{wall with { Owner=3 }}).Kind==FiniteIntervalKind.Unknown,"self face");
        Expect(Run(new[]{still},new[]{wall with { Role=FiniteFaceRole.Unknown }}).Kind==FiniteIntervalKind.Unknown,"unknown surface role");
        Expect(Run(new[]{still},new[]{wall with { Start=new(Vector3.Zero,Vector3.Zero,Vector3.Zero) }}).Kind==FiniteIntervalKind.Unknown,"degenerate face");
        Expect(Run(new[]{still},new[]{wall},65).Kind==FiniteIntervalKind.Unknown,"aggregate budget");
        Expect(Run(new[]{still},new[]{wall},gaps:GeometryGap.DrawBounds).Kind==FiniteIntervalKind.Unknown,"missing bounds");
        Expect(Run(new[]{still},Array.Empty<DeclaredFiniteFace>()).Kind==FiniteIntervalKind.Unknown,"absent inventory");
        r=Run(new[]{crossing,equipment with { VertexReserve=null }},new[]{wall});
        Expect(r.Kind==FiniteIntervalKind.Unknown&&r.Start==0&&r.End==0&&r.Swept==0&&r.Pairs==0,"no partial verdict");
        Console.WriteLine($"EFP_DECLARED_FINITE_INTERVAL_PASS ({n} assertions, declared geometry only)");
    }
}
