#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Numeric publication of an already corroborated finite physical contact.
// Never a clearance, delivery acknowledgement, recovery or movement permit.
internal sealed record Rc3ContactReceipt(long Sample,int Thread,uint Actor,uint Area,long Epoch,long Tick,
    Vector3 Root,Vector3 Facing,float Height,ReleaseWallBracket Bracket,long Schedule=0,bool HostTile=false)
{
    internal bool Matches(uint actor,uint area,long epoch,int thread,long now,Vector3 root,Vector3 facing)
        =>Sample>0&&Thread>0&&Thread==thread&&Actor!=0&&Actor==actor&&Area!=0&&Area==area&&
        Epoch>0&&Epoch==epoch&&now>=Tick&&unchecked((ulong)now-(ulong)Tick)<100&&
        FiniteWallFace.Finite(Root)&&FiniteWallFace.Finite(Facing)&&Root==root&&Facing==facing&&
        float.IsFinite(Height)&&Height>0&&Height<=4&&Bracket.Face>=0&&
        FiniteWallFace.Finite(Bracket.Near)&&FiniteWallFace.Finite(Bracket.Beyond)&&
        Bracket.Near!=Bracket.Beyond&&Bracket.Near.Z==Root.Z&&Bracket.Beyond.Z==Root.Z&&
        Bracket.Near==Bracket.DesiredNear&&Bracket.Beyond==Bracket.DesiredBeyond&&
        (Bracket.ReliefWitness is not Vector3 w||(HostTile&&FiniteWallFace.Finite(w)&&w.Z==Root.Z&&w!=Root));
}

internal static class Rc3HostStepPolicy
{
    internal static bool StepLength(float n)=>float.IsFinite(n)&&n>=.001f&&n<=.25f;
    internal static bool Chord(Vector3 root,float x,float y,float endX,float endY,out Vector2 delta)
    {
        delta=new(endX-x,endY-y);
        return FiniteWallFace.Finite(root)&&root.X==x&&root.Y==y&&StepLength(delta.Length());
    }
    // Native tile traversal is XY only. Keep the entire witness in one
    // strictly interior tile, on one known floor, not across a seam.
    internal static bool TileBracket(Vector3 root,Vector2 delta,in ReleaseWallBracket b,out int x,out int y)
    {
        x=y=0;
        if(!FiniteWallFace.Finite(root)||!StepLength(delta.Length())||
            root.Z==-6f||root.X<0||root.Y<0||root.X>1000000||root.Y>1000000||
            b.Near!=b.DesiredNear||b.Beyond!=b.DesiredBeyond||b.Near==b.Beyond)return false;
        int tx=(int)(root.X/10),ty=(int)(root.Y/10);
        bool Interior(Vector3 p)=>FiniteWallFace.Finite(p)&&p.Z==root.Z&&
            p.X>tx*10+.02f&&p.X<(tx+1)*10-.02f&&p.Y>ty*10+.02f&&p.Y<(ty+1)*10-.02f;
        if(!Interior(root)||!Interior(root+new Vector3(delta,0))||!Interior(b.Near)||!Interior(b.Beyond)||
            (b.ReliefWitness is Vector3 witness&&(!Interior(witness)||witness==root)))return false;
        x=tx;y=ty;return true;
    }
    internal static bool TileCorroborated(int near,int beyond,int repeat,bool stable,float rootZ,float nearZ)
        =>stable&&near==1&&beyond==0&&repeat==1&&float.IsFinite(rootZ)&&rootZ!=-6f&&nearZ==rootZ;
    // ComputeHeight returns -6 on missing terrain. Do not accept the sentinel,
    // sloped endpoints, native refusals, unknown results or stale evidence.
    internal static bool Refuse(int native,Vector3 root,float startHeight,float endHeight,
        bool ownerCurrent,bool contactCurrent)
        =>native==1&&ownerCurrent&&contactCurrent&&FiniteWallFace.Finite(root)&&
        root.Z!=-6f&&startHeight==root.Z&&endHeight==root.Z;
}
#endif
