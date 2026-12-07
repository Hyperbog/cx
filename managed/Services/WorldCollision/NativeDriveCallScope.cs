#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

// Observation scope only. A client callback serial is not a drive packet
// sequence, and a host line inside an update is not by itself a commit seam.
internal readonly record struct DriveInputAssociation(long Serial,bool Held,bool ReleaseGrace)
{
    internal bool Active=>Serial>0&&Held&&!ReleaseGrace;
}
internal struct NativeDriveCallScope
{
    internal const int DetailLimit=16;
    internal long HostSerial;
    internal long ClientSerial;
    internal nint Area;
    internal nint Path;
    internal int Calls;
    internal int Begin(nint area)
    {
        if(HostSerial<=0||Area==0||area!=Area)return 0;
        if(Calls==int.MaxValue)return 0;
        int order=++Calls;
        return order<=DetailLimit?order:0;
    }
}
#endif
