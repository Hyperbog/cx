#if CX_CONTACT_CAPTURE
namespace CX.Services.WorldCollision;

// Pure scheduler state. A thread ID alone is not a lease. Only an observed
// completed client phase followed by one server phase of the same outer
// Update may supply authority; nested, reversed or repeated phases poison it.
internal enum Rc3SchedulePhase { None,BeforeClient,Client,AfterClient,Host,AfterHost,Invalid }
internal struct Rc3ScheduleState
{
    internal long Token {get;private set;}
    internal Rc3SchedulePhase Phase {get;private set;}
    internal void Begin(long token)
    {Token=token;Phase=token>0?Rc3SchedulePhase.BeforeClient:Rc3SchedulePhase.Invalid;}
    internal void Poison()=>Phase=Rc3SchedulePhase.Invalid;
    internal bool Enter(bool client)
    {
        var expected=client?Rc3SchedulePhase.BeforeClient:Rc3SchedulePhase.AfterClient;
        if(Token<=0||Phase!=expected){Poison();return false;}
        Phase=client?Rc3SchedulePhase.Client:Rc3SchedulePhase.Host;return true;
    }
    internal void Leave(bool client)
    {
        if(Phase!=(client?Rc3SchedulePhase.Client:Rc3SchedulePhase.Host)){Poison();return;}
        Phase=client?Rc3SchedulePhase.AfterClient:Rc3SchedulePhase.AfterHost;
    }
    internal bool Current(long token,long epoch,int active,bool client)
        =>token>0&&Token==token&&epoch==token&&active==1&&
            Phase==(client?Rc3SchedulePhase.Client:Rc3SchedulePhase.Host);
}
#endif
