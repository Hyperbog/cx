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
