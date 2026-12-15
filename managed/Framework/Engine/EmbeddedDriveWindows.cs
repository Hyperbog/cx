#if CX_EMBEDDED_HOST_TRACE
using System.Runtime.InteropServices;

namespace CX.Framework;

/// <summary>Verified embedded host and keyboard prediction entries on Windows 8193.37-17.</summary>
internal static unsafe class EmbeddedDriveWindows
{
    private const int AppManagerRva = 0x12df970;

    internal static nint AiDrive { get; private set; }
    internal static nint DriveUpdate { get; private set; }
    internal static nint DirectLine { get; private set; }
    internal static nint SafeLocation { get; private set; }
    internal static nint PredictWalk { get; private set; }
    internal static delegate* unmanaged<nint, nint> GetObjectArea;
    internal static delegate* unmanaged<nint, uint, nint> FindController;
    internal static delegate* unmanaged<nint, nint> GetPlayerObject;
    internal static delegate* unmanaged<nint, int> IsMultiplayer;
    private static nint _appManager;
#if CX_EMBEDDED_HOST_CLEARANCE
    internal static delegate* unmanaged<nint, System.Numerics.Vector3*, float> ComputeHeight;
#endif
#if CX_EMBEDDED_HOST_CLEARANCE || CX_CAMERA_MOTION_REVIEW
    internal static delegate* unmanaged<nint, int, void> RetirePath;
    private const int DriveRefusedRva = 0xdf04e4;
    internal static uint DriveRefused => *(uint*)(EngineLayout.ImageBase + DriveRefusedRva);
#endif

    /// <summary>The server wrapper for the current embedded session.</summary>
    internal static nint Server
    {
        get
        {
            nint manager = *(nint*)_appManager;
            return manager == 0 ? 0 : new CX.Engine.CAppManager(manager).Server;
        }
    }

    internal static bool Bind(ExtenderLog log)
    {
        if (!OperatingSystem.IsWindows() || ClientBuilds.Current?.Name != "8193.37-17") return false;
        if (!EngineLayout.Require(log, "EmbeddedDrive", "CNWSObject", "CNWSArea", "CAppManager")) return false;
        _appManager = SymbolMap.Resolve(SymbolMap.AppManager, log);
        if (_appManager != EngineLayout.ImageBase + AppManagerRva) return false;
        AiDrive = Verified(log, "AIActionDrive", 0x3b8b60, 0x1670,
            "3bbd1c41cd4a955aa9b491c008fb9037e01abc83af73cc772aac3757cc9c2225");
        DriveUpdate = Verified(log, "DriveUpdateLocation", 0x3d4750, 0x440,
            "1b4f1e3ac8d9eece9ca638139fb79b1d938b2c07cbf0e30509256bbde2de381f");
        DirectLine = Verified(log, "TestDirectLine", 0x371d30, 0x4f0,
            "8ce46214d8f0f93d2be2c1f2348407aeb87a8a551d4b0f511060c19f13e79d71");
        SafeLocation = Verified(log, "ComputeSafeLocation", 0x36aa90, 0x5c0,
            "d0943cde372489aaebd3798127ee53a259143f1412fd7c1b975c1a095496a590");
        PredictWalk = Verified(log, "ClientSideWalkCommand", 0x7fdeb0, 0xc5f,
            "6ca70f153cf6e29eb7f1228c7fb575e59ca993f6328c1146908b69373bc7a5e3");
        GetObjectArea = (delegate* unmanaged<nint, nint>)Verified(log, "GetObjectArea", 0x494e80, 0x60,
            "9d79424f454b3b2654531fba3adafb869852ce8445fb01ec4565efba66354786");
        FindController = (delegate* unmanaged<nint, uint, nint>)Verified(log, "GetClientObjectByObjectId", 0x55b390, 0x10,
            "6e4b3af7c901906fe54a3067d0538f9386beef4330174ca4c282a3e4453e479e");
        nint lookup = Verified(log, "FindClientByObjectId", 0x55f720, 0x80,
            "d453ad9cbff7a22ab5b10a3ad8ec2a3dd1eb05874384d2ecd07de9f783a1230a");
        GetPlayerObject = (delegate* unmanaged<nint, nint>)Verified(log, "GetPlayerGameObject", 0x4ba840, 0x30,
            "f5e594c8dd6516a36aabf321509ae7867d59d14b3043cb86317ed228c722233d");
        IsMultiplayer = (delegate* unmanaged<nint, int>)Verified(log, "IsMultiplayer", 0x55b630, 0x10,
            "3c6e443b9446a817ea527beb25fe8b5ea2616104109b4b5fc79204758f6a7f3e");
#if CX_CAMERA_MOTION_REVIEW
        if (!EngineLayout.Require(log, "EmbeddedDrive.MotionReview", "CNWSCreature", "CNWSDrivePath")) return false;
#endif
#if CX_EMBEDDED_HOST_CLEARANCE
        if (!EngineLayout.Require(log, "EmbeddedDrive.Clearance", "CNWSCreature", "CNWSDrivePath") ||
            !EngineLayout.InImage(EngineLayout.ImageBase + DriveRefusedRva + sizeof(uint) - 1)) return false;
        ComputeHeight = (delegate* unmanaged<nint, System.Numerics.Vector3*, float>)Verified(log,
            "ComputeHeight", 0x36a210, 0x160, "85b776dc05c4f3dd9f2f48e4c3ae218fffe5a3624139a65b12ce650bce5df875");
        RetirePath = (delegate* unmanaged<nint, int, void>)Verified(log,
            "TerminateClientSidePath", 0x3da7f0, 0x80, "32cebea2ea49c4ea2aeb23ef998b147b1b0f8fc0759346e466619250bc803ec1");
        if (ComputeHeight == null || RetirePath == null) return false;
#endif

        return AiDrive != 0 && DriveUpdate != 0 && DirectLine != 0 && SafeLocation != 0 && PredictWalk != 0 &&
            GetObjectArea != null && FindController != null && lookup != 0 && GetPlayerObject != null && IsMultiplayer != null;
    }

#if CX_CAMERA_MOTION_REVIEW
    // RC3 prospective ordinary host step. This is NOT TestDirectLine:
    // CNWSArea::NoCreaturesOnLine(float,float,float,float,
    // CPathfindInformation*,int,int,unsigned int*,int) -> int.
    // DriveUpdateLocation calls CNWSArea virtual slot 1 at RVA 0x3d49d2;
    // zero branches to native refusal before its final height and root commit.
    // Bind only; the RC3 owner must explicitly install and scope a hook.
    internal static nint Rc3Update { get; private set; }
    internal static nint Rc3ClientLoop { get; private set; }
    internal static nint Rc3ServerLoop { get; private set; }
    internal static bool BindRc3Schedule(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        Rc3Update=Verified(log,"RC3 main Update",0x448b0,0x907,
            "47f3794a30cc608a9d046242fc502a797eca3baa7bdeb3baba95ef4c9616c0e2");
        Rc3ClientLoop=Verified(log,"RC3 client application loop",0x6db800,0x1c61,
            "83df2590ccf22efc5792fb22bcf6d4335c3d451399e7987b141e0fc3f68b98cb");
        Rc3ServerLoop=Verified(log,"RC3 server application loop",0x567380,0xf35,
            "b1e9e7b0ac5ba435186d88f2ac10dafc5f64db31e3d145dc650bd791c68ef2f3");
        return Rc3Update!=0&&Rc3ClientLoop!=0&&Rc3ServerLoop!=0;
    }
    // Tile-only native walkability, not the full TestDirectLine query.
    // These calls do not consume the creature's active path object. The
    // mesh traversal can initialize internal caches; it is not pure.
    internal static delegate* unmanaged<nint,float,float,float,float,int> Rc3TileLine;
    private static delegate* unmanaged<nint,int,int,nint> _rc3GetTile;
    internal static bool BindRc3LiveTile(ExtenderLog log)
    {
        Rc3TileLine=null;_rc3GetTile=null;
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        var line=Verified(log,"RC3 TestLineWalkable",0x372220,0x24e,
            "b4d3e327edd6e7e8bb11b4e4f272505c8e4a6f1745e0872c8284137f0c64cdeb");
        var tile=Verified(log,"RC3 GetTile(int,int)",0x36be10,0x30,
            "fa8db0d79630e718b3036216ece24f9ee899d2c8bc96d6598e5a69e60cdeca38");
        if(line==0||tile==0||
            Verified(log,"RC3 clipped tile walkability",0x4fd480,0x193,
            "d2884b3e8f2926e9c79f33a7701c4118e67151eb747d7ae68c384568121345ef")==0||
            Verified(log,"RC3 tile surface traversal",0x2bb580,0x9d6,
            "bd4588db13dae804636b048ffae7c7c627d03f497efe8e40848d587d827c8a84")==0)return false;
        _rc3GetTile=(delegate* unmanaged<nint,int,int,nint>)tile;
        Rc3TileLine=(delegate* unmanaged<nint,float,float,float,float,int>)line;
        return true;
    }

    // Only the synchronous, attested host area owner may read this identity.
    // GetTile bounds-checks x/y but not the area tile-array base.
    internal static bool Rc3TileIdentity(nint area,int x,int y,out (nint Tile,nint Model,nint Mesh) id)
    {
        id=default;
        if(_rc3GetTile==null||!Rc3HostStepAreaMatches(area)||*(nint*)(area+0x1c8)==0)return false;
        nint tile=_rc3GetTile(area,x,y);
        if(tile==0)return false;
        nint model=*(nint*)(tile+0x30);
        if(model==0)return false;
        nint mesh=*(nint*)(model+8);
        if(mesh==0)return false;
        id=(tile,model,mesh);return true;
    }
    internal static nint Rc3HostStepLine { get; private set; }
    private const int Rc3HostAreaVtableRva = 0xddad28;
    internal static delegate* unmanaged<nint, System.Numerics.Vector3*, float> Rc3FloorHeight;
    // CNWSObject::SetOrientation writes the three floats at +b0/+b8.
    internal static System.Numerics.Vector3 Rc3HostFacing(nint actor) => *(System.Numerics.Vector3*)(actor+0xb0);
    internal static bool BindRc3HostStep(ExtenderLog log)
    {
        Rc3HostStepLine = 0;
        Rc3FloorHeight = null;
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17"||
            DriveUpdate!=EngineLayout.ImageBase+0x3d4750)return false;
        if(Verified(log,"RC3 RunActions",0x4ac010,0x13b0,
            "c0cfc0570248fad53b768aa36864aec73ec8397413345b796c3a5ae5e50d2751")==0||
            Verified(log,"RC3 RemoveHead",0x1692a0,0x8c,
            "2e0146785a58f4d9a7a7ff71a4e89fa05fd4aca5362450bda6d2005050e72741")==0)return false;
        nint entry=Verified(log,"RC3 host NoCreaturesOnLine",0x36ec90,0x787,
            "d4fe1d7eb43d060a105f82291c3f26ac8226b26311906248a9767a04dc1f00b6");
        nint table=EngineLayout.ImageBase+Rc3HostAreaVtableRva;
        if(entry==0||!EngineLayout.InImage(table)||
            !EngineLayout.InImage(table+2*sizeof(nint)-1)||
            *(nint*)(table+sizeof(nint))!=entry)
        {
            log.Info("[efp-rc3] host step virtual slot not verified");
            return false;
        }
        nint facing=Verified(log,"RC3 CNWSObject orientation layout",0x49b910,0x16,
            "58f6600ffd83e1800e2cbe6770e05b95c0abf4dc68beff497dcdf84ea15d9a88");
        var height=(delegate* unmanaged<nint, System.Numerics.Vector3*, float>)Verified(log,
            "RC3 host ComputeHeight",0x36a210,0x160,"85b776dc05c4f3dd9f2f48e4c3ae218fffe5a3624139a65b12ce650bce5df875");
        if(facing==0||height==null)return false;
        Rc3FloorHeight=height;
        Rc3HostStepLine=entry;
        return true;
    }

    // Only call on a currently attested live host area, on its owning thread.
    // Do not apply to arbitrary, client, cached or unvalidated area pointers.
    internal static bool Rc3HostStepAreaMatches(nint area)
    {
        if(area==0||Rc3HostStepLine==0)return false;
        nint table=EngineLayout.ImageBase+Rc3HostAreaVtableRva;
        return *(nint*)area==table&&*(nint*)(table+sizeof(nint))==Rc3HostStepLine;
    }

    internal static nint CbmsWalk { get; private set; }
    internal static nint CbmsRun { get; private set; }
    internal static bool BindCbms(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        // Verify both accessors and every independent layout/replication
        // witness used by this build-specific candidate before installing.
        CbmsWalk=Verified(log,"CBMS GetWalkRate",0x396730,0x33,"4cfab6ada9104b884d56824af8cff693517308201bd98dada6b8d7b73db9acf4");
        CbmsRun=Verified(log,"CBMS GetRunRate",0x393080,0x33,"a9f327f34d89a7871b8ac93a0da824dfa973f7675bb829b728ea272aed8ebac8");
        return CbmsWalk!=0&&CbmsRun!=0&&
            Verified(log,"CBMS class",0x3fa4a0,0x22,"2d546167ebcc512a815939c246b15dc5fb99eec482c823ba18875400bf6eaf2d")!=0&&
            Verified(log,"CBMS class levels",0x3fa4f0,0xb8,"e438a51724d6b6ff8ee4f87aa53ba09fc0bf873940ec1a8fb5d6fc201d701324")!=0&&
            Verified(log,"CBMS race",0x52f6a0,0x97,"3ecab30a160539eada6f4932d8d00edffbf2efd915e49eb064a2191eca0e9755")!=0&&
            Verified(log,"CBMS abilities",0x3f4120,0x240,"85c4b242eb8be03b255fec41064c1e4afbcdf0a405c544d885c9c1e656af5111")!=0&&
            Verified(log,"CBMS STR base",0x4167d0,0x8c,"6a7112d7cc9ac258658c1e7ac64af8faa73e6696e73a8aec9339ed6eea746491")!=0&&
            Verified(log,"CBMS DEX base",0x415530,0x2b,"c7a1a7beefbff43d337d215efa9409f489c5efb1442d674511e26a5d74b57590")!=0&&
            Verified(log,"CBMS CON base",0x4152a0,0xa3,"fc8036ae1e4454714ec5f0029278ae6dd43ab59d2205534f332a3d857f8e857e")!=0&&
            Verified(log,"CBMS rate update detection",0x4caea8,0x5a,"75794b322a5d7c5dcefa087fa168bb091e1cf16e28b2449da75cb68503c3590d")!=0&&
            Verified(log,"CBMS rate update cache",0x4e5ed1,0x27,"45d2bb59e18fd89bc77c8af01f0a035393d17f324c05654e580e4eda0623c5ac")!=0&&
            Verified(log,"CBMS rate serialization",0x4ed458,0x38,"885289c668c90bf0bed89e0cd02f5fceb7610dae5808d9c515c631f84f1839ec")!=0;
    }

    internal static nint ReceiveAbortDrive { get; private set; }
    internal static bool BindReleaseStop(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17"||
            !EngineLayout.Require(log,"ReleaseGroundStop","CNWSDriveAction","CNWSDrivePath","CNWSCreature")||
            !EngineLayout.InImage(EngineLayout.ImageBase+DriveRefusedRva+sizeof(uint)-1)||DriveRefused!=3)return false;
        RetirePath=(delegate* unmanaged<nint,int,void>)Verified(log,"TerminateClientSidePath",
            0x3da7f0,0x80,"32cebea2ea49c4ea2aeb23ef998b147b1b0f8fc0759346e466619250bc803ec1");
        ReceiveAbortDrive=Verified(log,"ReceiveAbortDriveControl",0x452ba0,0x1a6,
            "162b9992f9d37975d0fee9be007dd62c8c24ed7c2c29632faf45d51dab7bedab");
        return RetirePath!=null&&ReceiveAbortDrive!=0;
    }

    internal static nint QueueAddTail { get; private set; }
    internal static bool BindQueueInsertion(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        if(Verified(log,"AddAction",0x48cb80,0x34d,
            "582bfeb74bb8b885aa9e6d66a781e2b228c0a56caf13337475187bbd68617f9a")==0)return false;
        QueueAddTail=Verified(log,"QueueAddTail",0x169030,0x73,
            "42b95d7d06d1554539aa5e44df4ec057bb547ad2753494bbb9586578052fc635");
        return QueueAddTail!=0;
    }
    internal static nint ReceiveDriveControl { get; private set; }
    internal static nint AddDriveAction { get; private set; }
    internal static nint SetPlayerGameObject { get; private set; }
    internal static bool BindDelivery(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        ReceiveDriveControl=Verified(log,"ReceiveDriveControl",0x452ec0,0x2e6,
            "9a16b2dacd9f11978d4cb87c05194e616eed6ce5b76ff3a21961a93f667789d4");
        AddDriveAction=Verified(log,"AddDriveAction",0x37e880,0x149,
            "6009ac88fcea2e2a0e5e9384b3f52a9667ab44c0b46749aa6521f0931268cfee");
        SetPlayerGameObject=Verified(log,"SetPlayerGameObject",0x4be5d0,0x2cc,
            "cd5d15967ad5e2489d249b98dd3dd712b771268b0afeb59aaad86b3f68e8f85f");
        return ReceiveDriveControl!=0&&AddDriveAction!=0&&SetPlayerGameObject!=0;
    }

    internal static nint InstallPath { get; private set; }
    internal static nint AdvancePath { get; private set; }
    internal static nint DriveControl { get; private set; }
    internal static bool BindLifetime(ExtenderLog log)
    {
        if(!OperatingSystem.IsWindows()||ClientBuilds.Current?.Name!="8193.37-17")return false;
        if(!EngineLayout.Require(log,"EmbeddedDrive.Lifetime","CNWSDriveAction","CNWCCreature","CNWCObject","CNWCArea"))return false;
        InstallPath=Verified(log,"ClientInstallPath",0x80b0d0,0x12d,
            "1ab46a8d755a0e109f658497d0faa4de3637e7f813a0f10ca410475fc3879e91");
        AdvancePath=Verified(log,"ClientAdvancePath",0x804bf0,0x42,
            "695ea9c56f6a56ac694f2cffae3c036e6689cea70be834824f19b18754d0ca97");
        DriveControl=Verified(log,"ClientDriveControl",0x7bf980,0x100,
            "387bd403863fe5bf19b5a700267db780ddc097c90e870e377961374997dccc44");
        return InstallPath!=0&&AdvancePath!=0&&DriveControl!=0;
    }
#endif

    private static nint Verified(ExtenderLog log, string name, int rva, int length, string expected)
    {
        nint code = EngineLayout.ImageBase + rva;
        if (EngineLayout.InImage(code) && EngineLayout.InImage(code + length - 1))
        {
            string actual = Convert.ToHexStringLower(Sha256.HashData(new ReadOnlySpan<byte>((void*)code, length)));
            if (actual == expected) return code;
        }
        log.Info($"[wcs-host] native code mismatch at {name}");
        return 0;
    }
}
#endif
