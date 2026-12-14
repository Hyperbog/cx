using CX.Engine;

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

    /// <summary>The embedded creature path consumed by DriveUpdateLocation.</summary>
    public static readonly int HostCreatureDrivePath = Field<CNWSDrivePath>("CNWSCreature", "drivePath");

    /// <summary>The host path currently supplying the area's drive query.</summary>
    public static readonly int HostAreaDrivePath = Field<nint>("CNWSArea", "drivePath");

    /// <summary>Drive action parameter at +0x50, read by verified Windows AIActionDrive at RVA 0x3b92ae.
    /// CNWSDriveAction is a scoped layout view of that action argument, not a claim of a distinct C++ class.</summary>
    public static readonly int HostDriveActionSequence = Field<int>("CNWSDriveAction", "sequence");

    /// <summary>Remaining drive continuations; native abort zeros this field.</summary>
    public static readonly int HostDriveActionRemaining = Field<int>("CNWSDriveAction", "remaining");

    /// <summary>Nonzero requests native route selection/recovery before the ordinary step.</summary>
    public static readonly int HostDriveActionRebuild = Field<int>("CNWSDriveAction", "rebuild");

    /// <summary>The drive packet sequence copied by AIActionDrive.</summary>
    public static readonly int HostPathSequence = Field<int>("CNWSDrivePath", "sequence");

    /// <summary>Number of float components stored in the host waypoint array.</summary>
    public static readonly int HostWaypointComponents = Field<int>("CNWSDrivePath", "waypointComponents");

    /// <summary>The XY waypoint array read by the embedded host's native drive step.</summary>
    public static readonly int HostWaypoints = Field<nint>("CNWSDrivePath", "waypoints");
}
