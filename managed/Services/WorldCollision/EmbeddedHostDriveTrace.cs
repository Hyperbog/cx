#if CX_EMBEDDED_HOST_TRACE
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

/// <summary>Records only the attested Peninsula keyboard approach and its single-player host drive.</summary>
public sealed unsafe class EmbeddedHostDriveTrace : IExtenderService
{
    private static ExtenderLog? _log;
    private static bool _ready;
    private static long _sequence;
    private static int _lines;
    private const int LineLimit = 640;
    private const long LeaseMs = 250;
    private static ClientArea? _area;
    [ThreadStatic] private static nint _clientActor;
    [ThreadStatic] private static HostDrive _drive;

    private static delegate* unmanaged<nint, nint, uint> _ai;
    private static delegate* unmanaged<nint, int, uint> _update;
    private static delegate* unmanaged<nint, float, float, float, float, float, float, int, int> _line;
    private static delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int> _recover;
    private static delegate* unmanaged<nint, Vector3*, byte, byte, int> _walk;

    private sealed record ClientArea(uint Id, long Tick);
    private readonly record struct HostDrive(nint Actor, nint Area, long Sequence);

    public void Initialize(ExtenderLog log, HookService hooks)
    {
        _log = log;
        if (!EmbeddedDriveWindows.Bind(log))
        {
            log.Info("[wcs-host] disabled native verification failed");
            return;
        }
        _ai = (delegate* unmanaged<nint, nint, uint>)hooks.InstallAt(EmbeddedDriveWindows.AiDrive,
            (nint)(delegate* unmanaged<nint, nint, uint>)&OnAiDrive, "WCS host AIActionDrive");
        _update = (delegate* unmanaged<nint, int, uint>)hooks.InstallAt(EmbeddedDriveWindows.DriveUpdate,
            (nint)(delegate* unmanaged<nint, int, uint>)&OnDriveUpdate, "WCS host DriveUpdateLocation");
        _line = (delegate* unmanaged<nint, float, float, float, float, float, float, int, int>)hooks.InstallAt(
            EmbeddedDriveWindows.DirectLine,
            (nint)(delegate* unmanaged<nint, float, float, float, float, float, float, int, int>)&OnDirectLine,
            "WCS host TestDirectLine");
        _recover = (delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int>)hooks.InstallAt(
            EmbeddedDriveWindows.SafeLocation,
            (nint)(delegate* unmanaged<nint, Vector3*, float, nint, int, Vector3*, int>)&OnRecover,
            "WCS host ComputeSafeLocation");
        _walk = (delegate* unmanaged<nint, Vector3*, byte, byte, int>)hooks.InstallAt(EmbeddedDriveWindows.PredictWalk,
            (nint)(delegate* unmanaged<nint, Vector3*, byte, byte, int>)&OnPredictWalk, "WCS client ClientSideWalkCommand");
        _ready = _ai != null && _update != null && _line != null && _recover != null && _walk != null;
        log.Info(_ready ? "[wcs-host] enabled observe-only" : "[wcs-host] disabled a hook failed preparation");
    }

    internal static ClientLease BeginClient(nint player)
    {
        nint previous = _clientActor;
        _clientActor = 0;
        if (!_ready || _log == null || Volatile.Read(ref _lines) >= LineLimit) return new(previous);
        if (player == 0 || !PeninsulaClearance.TryAttest(player, _log, requireNearbyDesired: false,
                out uint area, out _, out _))
        {
            Volatile.Write(ref _area, null);
            return new(previous);
        }
        var old = Volatile.Read(ref _area);
        long now = Environment.TickCount64;
        if (old == null || old.Id != area || now - old.Tick >= LeaseMs / 2)
            Volatile.Write(ref _area, new(area, now));
        _clientActor = player;
        return new(previous);
    }

    internal readonly struct ClientLease(nint previous) : IDisposable
    {
        public void Dispose() => _clientActor = previous;
    }

    [UnmanagedCallersOnly]
    private static uint OnAiDrive(nint actor, nint action)
    {
        var old = _drive;
        _drive = default;
        try
        {
            var local = Volatile.Read(ref _area);
            if (!_ready || local == null || actor == 0 || action == 0 || Volatile.Read(ref _lines) >= LineLimit ||
                Environment.TickCount64 - local.Tick >= LeaseMs) return _ai(actor, action);
            var obj = new CNWSObject(actor);
            Vector3 root = obj.Position;
            if (!RootNear(root)) return _ai(actor, action);
            nint server = EmbeddedDriveWindows.Server;
            if (server == 0 || EmbeddedDriveWindows.IsMultiplayer(server) != 0) return _ai(actor, action);
            nint controller = EmbeddedDriveWindows.FindController(server, obj.Id);
            if (controller == 0 || EmbeddedDriveWindows.GetPlayerObject(controller) != actor) return _ai(actor, action);
            nint area = EmbeddedDriveWindows.GetObjectArea(actor);
            if (area == 0) return _ai(actor, action);

            uint hostArea = new CNWSArea(area).Id;
            long seq = Interlocked.Increment(ref _sequence);
            if (hostArea != local.Id)
            {
                Write(FormattableString.Invariant($"n={seq} event=area_mismatch host={hostArea:x8} client={local.Id:x8}"));
                return _ai(actor, action);
            }
            _drive = new(actor, area, seq);
            Write(FormattableString.Invariant($"n={seq} event=host_begin area={hostArea:x8} actor={obj.Id:x8} root={root}"));
            uint result = _ai(actor, action);
            Write(FormattableString.Invariant($"n={seq} event=host_end result={result} root={obj.Position}"));
            return result;
        }
        finally { _drive = old; }
    }

    [UnmanagedCallersOnly]
    private static uint OnDriveUpdate(nint actor, int gait)
    {
        var scope = _drive;
        if (actor == 0 || actor != scope.Actor) return _update(actor, gait);
        var obj = new CNWSObject(actor);
        Vector3 start = obj.Position;
        uint result = _update(actor, gait);
        Vector3 end = obj.Position;
        Write(FormattableString.Invariant($"n={scope.Sequence} event=host_step result={result} from={start} to={end} overlap={BlocksCandidate(start, start, end)}"));
        return result;
    }

    [UnmanagedCallersOnly]
    private static int OnDirectLine(nint area, float x, float y, float endX, float endY, float space, float height, int flags)
    {
        int result = _line(area, x, y, endX, endY, space, height, flags);
        var scope = _drive;
        if (area == 0 || area != scope.Area) return result;
        Write(FormattableString.Invariant($"n={scope.Sequence} event=host_line start=({x:R},{y:R}) end=({endX:R},{endY:R}) space={space:R} height={height:R} flags={flags} result={result}"));
        return result;
    }

    [UnmanagedCallersOnly]
    private static int OnRecover(nint area, Vector3* requested, float radius, nint path, int straight, Vector3* recovered)
    {
        var scope = _drive;
        if (area == 0 || area != scope.Area || requested == null || recovered == null)
            return _recover(area, requested, radius, path, straight, recovered);
        Vector3 root = new CNWSObject(scope.Actor).Position;
        Vector3 input = *requested;
        int result = _recover(area, requested, radius, path, straight, recovered);
        if (result == 0)
            Write(FormattableString.Invariant($"n={scope.Sequence} event=host_recovery result=0 root={root} request={input}"));
        else
        {
            Vector3 end = *recovered;
            Write(FormattableString.Invariant($"n={scope.Sequence} event=host_recovery result={result} root={root} request={input} end={end} overlap={BlocksCandidate(root, root, end)}"));
        }
        return result;
    }

    [UnmanagedCallersOnly]
    private static int OnPredictWalk(nint actor, Vector3* endpoint, byte flags, byte drive)
    {
        if (actor == 0 || actor != _clientActor || endpoint == null) return _walk(actor, endpoint, flags, drive);
        Vector3 root = new CNWCObject(actor).Position;
        Vector3 desired = new CNWCCreature(actor).DesiredPos;
        Vector3 request = *endpoint;
        int result = _walk(actor, endpoint, flags, drive);
        Vector3 chosen = result == 1 ? *endpoint : request;
        Write(FormattableString.Invariant($"event=client_walk actor={new CNWCObject(actor).Id:x8} root={root} desired={desired} request={request} chosen={chosen} flags={flags} drive={drive} result={result} overlap={BlocksCandidate(root, desired, chosen)}"));
        return result;
    }

    private static void Write(string detail)
    {
        int row = Interlocked.Increment(ref _lines);
        if (row <= LineLimit)
            _log?.Info($"[wcs-host] row={row} tick_ms={Environment.TickCount64} {detail}");
        else if (row == LineLimit + 1)
            _log?.Info("[wcs-host] capture limit reached");
    }
}
#endif
