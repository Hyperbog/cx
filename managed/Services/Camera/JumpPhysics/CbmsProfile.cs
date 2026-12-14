using System;
using System.Buffers.Binary;

namespace CX.Services.Camera;

// Deterministic video-game adaptation, NOT a tabletop skill check.
// Race IDs follow the stock racialtypes.2da (0..6). Native class/effect
// speed bonuses remain in the original server getter; do not add them twice.
internal readonly record struct CbmsProfile(int Race,int Str,int Dex,int Con,int Barbarian,int Monk,int Levels)
{
    internal bool Valid=>Race>=0&&Race<=6&&Str is >=1 and <=100&&Dex is >=1 and <=100&&
        Con is >=1 and <=100&&Levels is >=1 and <=255&&Barbarian>=0&&Monk>=0&&Barbarian+Monk<=Levels;
    private static int Mod(int value)=>(int)MathF.Floor((value-10)*.5f);
    private float RaceScale=>Race is 0 or 2 or 3?2f/3f:1f;
    internal float GroundScale(bool run)
    {
        if(!Valid)return 1;
        float ability=run?1f+.035f*Mod(Str)+.025f*Mod(Dex)+.015f*Mod(Con):
            1f+.025f*Mod(Dex)+.01f*Mod(Con);
        return RaceScale*Math.Clamp(ability,.8f,1.2f);
    }
    internal float ApplyRate(float native,bool run)
        =>Valid&&float.IsFinite(native)&&native>0&&native<=50000?native*GroundScale(run):native;
    internal float JumpImpulse
    {
        get
        {
            if(!Valid)return 5f;
            float training=MathF.Max(Barbarian>0?.04f:0f,MathF.Min(.12f,Monk*.008f));
            float factor=1f+.025f*Mod(Str)+.015f*Mod(Dex)+.01f*Mod(Con)+training;
            return 5f*MathF.Sqrt(RaceScale)*Math.Clamp(factor,.8f,1.2f);
        }
    }
    internal float JumpRiseLimit=>1.15f*(JumpImpulse/5f)*(JumpImpulse/5f);

    // Read-only Windows 8193.37-17 layout. The live adapter verifies the
    // executable witnesses before using this decoder. No native addresses
    // escape the reader. Base ability bytes, not effect-modified getters.
    internal const int StatsBytes=0xd3e;
    internal static bool TryDecode(ReadOnlySpan<byte> data,ulong actor,out CbmsProfile value)
    {
        value=default;
        if(data.Length<StatsBytes||actor==0||BinaryPrimitives.ReadUInt64LittleEndian(data[0x30..])!=actor)return false;
        int count=data[0xd8],total=0,barb=0,monk=0;
        if(count is <1 or >8)return false;
        Span<byte> seen=stackalloc byte[8];
        for(int i=0;i<count;i++)
        {
            int pos=0x25c+i*0x188;
            byte cls=data[pos],level=data[pos+1];
            if(cls==255||level==0||seen[..i].Contains(cls))return false;
            seen[i]=cls;total+=level;
            if(cls==0)barb=level;
            if(cls==5)monk=level;
        }
        var decoded=new CbmsProfile(BinaryPrimitives.ReadUInt16LittleEndian(data[0xd20..]),
            data[0xd38],data[0xd3a],data[0xd3c],barb,monk,total);
        if(!decoded.Valid)return false;
        value=decoded;return true;
    }
}
