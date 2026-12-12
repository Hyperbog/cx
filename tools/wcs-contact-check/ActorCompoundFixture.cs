using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class ActorCompoundFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Compound: "+why);}
        var box=new SampleBodyBox(Vector3.Zero,Vector3.One,true);
        ActorPartEnvelope[] expected=[new(1,10,ActorPartRole.Body,Vector3.Zero,1),
            new(2,11,ActorPartRole.Attachment,Vector3.Zero,1),new(3,12,ActorPartRole.Attachment,Vector3.Zero,1)];
        var body=new ActorCompoundPart(1,10,ActorAttachmentKind.DirectBody,0,0,"body","torso",null,
            false,Matrix4x4.Identity,1,1,2,1,box,GeometryGap.None);
        ActorCompoundPart[] rows=[body,body with { Owner=2,Part=11,Kind=ActorAttachmentKind.ComposedPiece,Parent=1,Anchor=4 },
            body with { Owner=3,Part=12,Kind=ActorAttachmentKind.IndependentAttachment,Parent=1,Anchor=5 }];
        ActorCompoundSample? Read()=>ActorCompoundSample.Create(1,Vector3.Zero,expected,rows,10,GeometryGap.None);
        var a=Read();
        Expect(a!=null&&a.Numeric==3&&a.Direct==1&&a.Composed==1&&a.Independent==1,"separate topology");
        Expect(a!=null&&a.Gaps!=GeometryGap.None,"permanent gaps");
        Expect(a!=null&&Read() is { } same&&a.Same(same),"repeat");
        rows[2]=rows[2] with { Bounds=default };
        Expect(Read() is { Numeric:2 } partial&&(partial.Gaps&GeometryGap.DrawBounds)!=0,"missing box");
        Expect(a!=null&&a.Parts[2].Bounds.Valid,"owned copy");
        Expect(a!=null&&Read() is { } changed&&!a.Same(changed),"changed bounds");
        rows[2]=rows[2] with { Kind=ActorAttachmentKind.Unknown };
        Expect(Read() is { Unclassified:1 },"unknown topology");
        rows[2]=rows[2] with { Kind=ActorAttachmentKind.EffectAttachment };
        Expect(Read() is { Effects:1 },"effect not weapon");
        rows[2]=rows[2] with { Part=11 };
        Expect(Read()==null,"mismatched identity");
        rows[2]=rows[2] with { Part=12,Bounds=box,RangeGeneration=0 };
        Expect(Read() is { Numeric:3 },"fresh arena generation zero");
        var zero=Read();
        rows[2]=rows[2] with { RangeGeneration=1 };
        Expect(zero!=null&&Read() is { } recycled&&!zero.Same(recycled),"arena generation change");
        rows[2]=rows[2] with { RangeGeneration=-1 };
        Expect(Read()==null,"negative range generation");
        rows[2]=rows[2] with { RangeGeneration=1,Bounds=new(Vector3.One,Vector3.Zero,true) };
        Expect(Read()==null,"inverted bounds");
        Expect(ActorCompoundSample.Create(1,Vector3.Zero,expected,rows.AsSpan(0,2),10,0)==null,"omitted row");
        Console.WriteLine($"EFP_ACTOR_COMPOUND_REFERENCE_PASS ({n} assertions, sampled CPU geometry only)");
    }
}
