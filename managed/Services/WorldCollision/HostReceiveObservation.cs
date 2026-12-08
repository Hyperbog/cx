#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

// Describes an observed call relationship, never packet delivery to the
// client, action-node lifetime, path acceptance or movement authority.
internal struct HostReceiveObservation
{
    internal long Serial,Epoch;
    internal nint Actor;
    internal int Calls;
    internal bool EnterAction(nint actor,long epoch)
    {
        if(Serial<=0||Epoch<=0||epoch!=Epoch||Actor==0||actor!=Actor)return false;
        if(Calls==int.MaxValue)return false;
        Calls++;
        return true;
    }
    internal static bool ClientSequenceGate(bool driving,int received,byte current)
        =>received is >=0 and <=255&&(!driving||received==0||received==current);
}
#endif
