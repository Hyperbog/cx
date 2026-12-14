#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    internal static readonly KnobGroup CbmsGroup=KnobGroup.Declare("cbms","Controls","Enhanced First Person",
        order:524,title:"Character movement (single player)");
    internal static readonly Knob<bool> CbmsEnabled=CbmsGroup.Toggle("enabled","Character-based walk, run and jump",
        false,Tier.Advanced,Effect.Restart,help:"Experimental base race/ability movement; native class bonuses and effects retained. Applies to the local controlled character in all camera modes.");
    private static delegate* unmanaged<nint,float> _cbmsWalk,_cbmsRun;
    private static bool _cbmsReady;
    private sealed record CbmsSample(uint Actor,uint Area,long Epoch,long Tick,CbmsProfile Profile);
    private static CbmsSample? _cbmsSample;
    private static void InstallCbms(ExtenderLog log,HookService hooks)
    {
        if(!CbmsEnabled.Boot||!_deliveryReady||!EmbeddedDriveWindows.BindCbms(log))return;
        _cbmsWalk=(delegate* unmanaged<nint,float>)hooks.InstallAt(EmbeddedDriveWindows.CbmsWalk,
            (nint)(delegate* unmanaged<nint,float>)&OnCbmsWalk,"CBMS native walk rate");
        _cbmsRun=(delegate* unmanaged<nint,float>)hooks.InstallAt(EmbeddedDriveWindows.CbmsRun,
            (nint)(delegate* unmanaged<nint,float>)&OnCbmsRun,"CBMS native run rate");
        _cbmsReady=_cbmsWalk!=null&&_cbmsRun!=null;
        log.Info(_cbmsReady?"[cbms] single-player native rate candidate ready":"[cbms] incomplete hooks; native rates retained");
    }

    [DllImport("kernel32.dll",ExactSpelling=true)]
    private static extern int ReadProcessMemory(nint process,nint address,byte* data,nuint size,out nuint read);
    private static bool Copy(nint address,int offset,Span<byte> data)
    {
        ulong a=unchecked((ulong)address);
        if(a<0x10000||a>0x00007fffffffffffUL||offset<0||data.IsEmpty||
            a>0x00007fffffffffffUL-(ulong)offset-(ulong)(data.Length-1))return false;
        fixed(byte* p=data)
            return ReadProcessMemory((nint)(-1),unchecked((nint)(a+(ulong)offset)),p,
                (nuint)data.Length,out nuint read)!=0&&read==(nuint)data.Length;
    }
    private static bool ReadProfile(nint actor,out CbmsProfile profile)
    {
        profile=default;
        Span<byte> ptr=stackalloc byte[8];
        Span<byte> data=stackalloc byte[CbmsProfile.StatsBytes];
        if(!Copy(actor,0xad0,ptr))return false;
        ulong stats=BinaryPrimitives.ReadUInt64LittleEndian(ptr);
        nint at=unchecked((nint)stats);
        if(!Copy(at,0,data)||!CbmsProfile.TryDecode(data,unchecked((ulong)actor),out var first)||
            !Copy(actor,0xad0,ptr)||BinaryPrimitives.ReadUInt64LittleEndian(ptr)!=stats||
            !Copy(at,0,data)||!CbmsProfile.TryDecode(data,unchecked((ulong)actor),out var second)||
            first!=second||!Copy(actor,0xad0,ptr)||BinaryPrimitives.ReadUInt64LittleEndian(ptr)!=stats)return false;
        profile=first;return true;
    }
    private static float ReviewCbmsRate(nint actor,float native,bool run)
    {
        if(!_cbmsReady||actor==0||!float.IsFinite(native)||native<0||native>50000)return native;
        try
        {
            long epoch=StableControllerEpoch();
            if(epoch<=0||!SinglePlayer())return native;
            nint server=EmbeddedDriveWindows.Server;
            uint id=new CNWSObject(actor).Id;
            nint controller=EmbeddedDriveWindows.FindController(server,id);
            if(controller==0||EmbeddedDriveWindows.GetPlayerObject(controller)!=actor)return native;
            nint area=EmbeddedDriveWindows.GetObjectArea(actor);
            if(area==0||!ReadProfile(actor,out var profile))return native;
            uint areaId=new CNWSArea(area).Id;
            if(epoch!=StableControllerEpoch()||!SinglePlayer()||EmbeddedDriveWindows.Server!=server||
                EmbeddedDriveWindows.FindController(server,id)!=controller||
                EmbeddedDriveWindows.GetPlayerObject(controller)!=actor||
                EmbeddedDriveWindows.GetObjectArea(actor)!=area)return native;
            long now=Environment.TickCount64;
            var last=Volatile.Read(ref _cbmsSample);
            if(last==null||last.Actor!=id||last.Area!=areaId||last.Epoch!=epoch||
                last.Profile!=profile||now<last.Tick||now-last.Tick>=250)
                Volatile.Write(ref _cbmsSample,new CbmsSample(id,areaId,epoch,now,profile));
            // Original getters also feed native update detection and
            // serialization. Do not separately multiply client rate fields.
            return profile.ApplyRate(native,run);
        }
        catch(Exception){return native;}
    }
    [UnmanagedCallersOnly]
    private static float OnCbmsWalk(nint actor)=>ReviewCbmsRate(actor,_cbmsWalk(actor),false);
    [UnmanagedCallersOnly]
    private static float OnCbmsRun(nint actor)=>ReviewCbmsRate(actor,_cbmsRun(actor),true);

    internal static bool TryCbmsJump(AirMovementIdentity owner,out CbmsProfile profile)
    {
        profile=default;
        if(!_cbmsReady||!owner.Valid||!SinglePlayer())return false;
        var sample=Volatile.Read(ref _cbmsSample);
        long now=Environment.TickCount64;
        if(sample==null||sample.Epoch<=0||sample.Epoch!=StableControllerEpoch()||
            now<sample.Tick||now-sample.Tick>=2000||!sample.Profile.Valid||
            !MatchesArea(sample.Actor,owner.ActorId,ImageNames.ServerIdBit)||
            !MatchesArea(sample.Area,owner.AreaId,ImageNames.ServerIdBit))return false;
        profile=sample.Profile;return true;
    }
}
#endif
