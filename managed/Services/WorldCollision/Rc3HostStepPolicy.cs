#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Numeric publication of an already corroborated finite physical contact.
// Never a clearance, delivery acknowledgement, recovery or movement permit.
internal sealed record Rc3ContactReceipt(long Sample,int Thread,uint Actor,uint Area,long Epoch,long Tick,
    Vector3 Root,Vector3 Facing,float Height,ReleaseWallBracket Bracket,long Schedule=0)
{
    internal bool Matches(uint actor,uint area,long epoch,int thread,long now,Vector3 root,Vector3 facing)
        =>Sample>0&&Thread>0&&Thread==thread&&Actor!=0&&Actor==actor&&Area!=0&&Area==area&&
        Epoch>0&&Epoch==epoch&&now>=Tick&&unchecked((ulong)now-(ulong)Tick)<100&&
        FiniteWallFace.Finite(Root)&&FiniteWallFace.Finite(Facing)&&Root==root&&Facing==facing&&
        float.IsFinite(Height)&&Height>0&&Height<=4&&Bracket.Face>=0&&
        FiniteWallFace.Finite(Bracket.Near)&&FiniteWallFace.Finite(Bracket.Beyond)&&
        Bracket.Near!=Bracket.Beyond&&Bracket.Near.Z==Root.Z&&Bracket.Beyond.Z==Root.Z&&
        Bracket.Near==Bracket.DesiredNear&&Bracket.Beyond==Bracket.DesiredBeyond;
}

internal static class Rc3HostStepPolicy
{
    internal static bool StepLength(float n)=>float.IsFinite(n)&&n>=.001f&&n<=.25f;
    internal static bool Chord(Vector3 root,float x,float y,float endX,float endY,out Vector2 delta)
    {
        delta=new(endX-x,endY-y);
        return FiniteWallFace.Finite(root)&&root.X==x&&root.Y==y&&StepLength(delta.Length());
    }
    // ComputeHeight returns -6 on missing terrain. Do not accept the sentinel,
    // sloped endpoints, native refusals, unknown results or stale evidence.
    internal static bool Refuse(int native,Vector3 root,float startHeight,float endHeight,
        bool ownerCurrent,bool contactCurrent)
        =>native==1&&ownerCurrent&&contactCurrent&&FiniteWallFace.Finite(root)&&
        root.Z!=-6f&&startHeight==root.Z&&endHeight==root.Z;
}
#endif
