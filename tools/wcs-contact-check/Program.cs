using System;
using System.Numerics;
using CX.Services.WorldCollision;

if (!NativeContactTrace.SelfCheck())
    throw new InvalidOperationException("WCS contact buffer/region/scope check failed");
Console.WriteLine("WCS_CONTACT_SELFCHECK_PASS");

// Engine-free typed doubles solely to compile the actual observer for its pure self-check.
// They do not test engine layout, native hooks or live movement.
namespace CX.Engine
{
    internal readonly struct CNWCCreature
    {
        public IntPtr Ptr => default;
        public Vector3 DesiredPos => default;
        public int WaypointCount => 0;
        public IntPtr Waypoints => default;
        public IntPtr WaypointCursor => default;
        public int Driving => 0;
        public int PathFromServer => 0;
        public long CorrectionMs => 0;
    }
    internal readonly struct CNWCArea
    {
        public IntPtr Ptr => default;
        public uint Id => 0;
    }
    internal readonly struct CNWCObject
    {
        public CNWCObject(IntPtr ptr) { }
        public uint Id => 0;
        public Vector3 Position => default;
    }
}
namespace CX.Framework
{
    internal sealed class ExtenderLog
    {
        public void Info(string message) => Console.WriteLine(message);
    }
}
