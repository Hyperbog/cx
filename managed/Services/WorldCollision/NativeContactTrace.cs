#if CX_CONTACT_CAPTURE
using System;
using System.Diagnostics;
using System.Numerics;
using CX.Engine;
using CX.Framework;

namespace CX.Services.WorldCollision;

// Temporary observer of existing CX-issued movement queries only. Never a collision authority.
internal static class NativeContactTrace
{
    private const int Capacity = 4096;
    private static readonly object Gate = new();
    private static readonly Entry[] Entries = new Entry[Capacity];
    private static ExtenderLog? _log;
    private static long _start;
    private static int _count, _dropped, _serial;
    private static bool _finished;
    private static IntPtr _player, _area;
    private static uint _playerId, _areaId;
    [ThreadStatic] private static int _scope;
    [ThreadStatic] private static string? _phase;

    // Query uses A/B as endpoints, state uses A/B as actual/desired, request uses A as wish.
    private readonly record struct Entry(long Tick, int Scope, string Phase, string Kind,
        Vector3 A, Vector3 B, float Space, float Radius, float Height, int Creatures,
        int Result, long Count, bool CursorAtStart, bool HasPath, int Driving, int FromServer, long Correction);

    internal readonly record struct Scope(int Previous, string? PreviousPhase) : IDisposable
    {
        public void Dispose() { _scope = Previous; _phase = PreviousPhase; }
    }

    internal static void Configure(ExtenderLog log) => _log = log;

    private static bool InRegion(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)
        && p.X >= 139f && p.X <= 144f && p.Y >= 43f && p.Y <= 47f && MathF.Abs(p.Z - 4.2f) <= .6f;

    internal static Scope Begin(CNWCCreature creature, CNWCArea area, string phase, bool arm, Vector3 wish)
    {
        var old = new Scope(_scope, _phase);
        _scope = 0; _phase = null;
        try
        {
            lock (Gate)
            {
                if (_finished || _log == null) return old;
                var actor = new CNWCObject(creature.Ptr);
                if (_start == 0)
                {
                    // First eligible keyboard request near the reproduction; not an area-name assertion.
                    if (!arm || !InRegion(actor.Position)) return old;
                    _start = Stopwatch.GetTimestamp();
                    _player = creature.Ptr; _area = area.Ptr;
                    _playerId = actor.Id; _areaId = area.Id;
                }
                if (creature.Ptr != _player || area.Ptr != _area || actor.Id != _playerId || area.Id != _areaId)
                    return old;
                _scope = ++_serial; _phase = phase;
            }
            State("begin", creature);
            if (arm) Add(new Entry(Stopwatch.GetTimestamp(), _scope, phase, "request", wish, default,
                0, 0, 0, 0, 0, 0, false, false, 0, 0, 0));
        }
        catch (Exception) { _scope = 0; _phase = null; }
        return old;
    }

    internal static void Phase(string phase) { if (_scope != 0) _phase = phase; }

    internal static void Note(string kind)
    {
        if (_scope == 0) return;
        Add(new Entry(Stopwatch.GetTimestamp(), _scope, _phase!, kind, default, default,
            0, 0, 0, 0, 0, 0, false, false, 0, 0, 0));
    }

    internal static void State(string kind, CNWCCreature creature, int result = 0)
    {
        if (_scope == 0) return;
        try
        {
            if (creature.Ptr != _player) return;
            var actor = new CNWCObject(creature.Ptr);
            if (actor.Id != _playerId) return;
            Add(new Entry(Stopwatch.GetTimestamp(), _scope, _phase!, kind, actor.Position, creature.DesiredPos,
                0, 0, 0, 0, result, (long)creature.WaypointCount, creature.Waypoints != IntPtr.Zero &&
                creature.WaypointCursor == creature.Waypoints, creature.Waypoints != IntPtr.Zero,
                (int)creature.Driving, (int)creature.PathFromServer, (long)creature.CorrectionMs));
        }
        catch (Exception) { Note("state_unavailable"); }
    }

    internal static void Query(CNWCArea area, IntPtr creature, Vector3 from, Vector3 to, float space,
        float radius, float height, int creatures, int result)
    {
        if (_scope == 0 || creature != _player || area.Ptr != _area) return;
        Add(new Entry(Stopwatch.GetTimestamp(), _scope, _phase!, "query", from, to,
            space, radius, height, creatures, result, 0, false, false, 0, 0, 0));
    }

    private static void Add(in Entry e)
    {
        try
        {
            lock (Gate)
            {
                if (_finished || _start == 0 || e.Tick - _start >= 12 * Stopwatch.Frequency) return;
                if (_count < Capacity) Entries[_count++] = e;
                else if (_dropped < int.MaxValue) _dropped++;
            }
        }
        catch (Exception) { /* Observer must not change the native decision. */ }
    }

    internal static void Pump()
    {
        try
        {
            lock (Gate)
            {
                if (_finished || _start == 0 || Stopwatch.GetTimestamp() - _start < 12 * Stopwatch.Frequency) return;
                _finished = true;
            }
            var log = _log;
            if (log == null) return;
            log.Info(FormattableString.Invariant($"[wcs-contact] BEGIN frequency={Stopwatch.Frequency} start={_start} player={_playerId} area={_areaId} records={_count} dropped={_dropped}"));
            for (int i = 0; i < _count; i++)
            {
                Entry e = Entries[i];
                log.Info(FormattableString.Invariant($"[wcs-contact] seq={i} tick={e.Tick} scope={e.Scope} phase={e.Phase} event={e.Kind} a={e.A.X:R},{e.A.Y:R},{e.A.Z:R} b={e.B.X:R},{e.B.Y:R},{e.B.Z:R} space={e.Space:R} radius={e.Radius:R} height={e.Height:R} creatures={e.Creatures} result={e.Result} count={e.Count} cursor_at_start={e.CursorAtStart} has_path={e.HasPath} driving={e.Driving} server={e.FromServer} correction={e.Correction}"));
            }
            log.Info(FormattableString.Invariant($"[wcs-contact] END records={_count} dropped={_dropped}"));
        }
        catch (Exception) { /* Incomplete capture is not a verdict. */ }
    }
}
#endif
