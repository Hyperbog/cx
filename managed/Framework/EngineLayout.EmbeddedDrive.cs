namespace CX.Framework;

public static unsafe partial class EngineLayout
{
    /// <summary>The embedded host object ID read by TerminateClientSidePath.</summary>
    public static readonly int HostObjectId = Field<uint>("CNWSObject", "id");

    /// <summary>The server XYZ read and committed by CNWSObject::SetPosition.</summary>
    public static readonly int HostObjectPosition = Field<System.Numerics.Vector3>("CNWSObject", "position");

    /// <summary>The authoritative area ID checked against the drive message by DriveControl.</summary>
    public static readonly int HostAreaId = Field<uint>("CNWSArea", "id");

    /// <summary>The server wrapper loaded by the embedded DriveControl message handler.</summary>
    public static readonly int AppManagerServer = Field<nint>("CAppManager", "server");
}
