#if CX_CONTACT_CAPTURE
using System;
using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using CX.Alloy.Db;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

// Temporary observer of existing CX-issued movement queries only. Never a collision authority.
internal static partial class NativeContactTrace
{
    private const int ScopeLimit = 64;
    private static readonly object Gate = new();
    private static readonly Capture StateOfCapture = new();
    [ThreadStatic] private static Scope? _scope;

    private sealed class Capture
    {
        internal readonly ContactWindow Window = new();
        internal ExtenderLog? Log;
        internal long Start;
        internal bool Finished, IdentityChanged;
        internal IntPtr Player, Area;
        internal uint PlayerId, AreaId;
        internal int Serial, OpenScopes;
    }

    // Query uses A/B as endpoints, state uses A/B as actual/desired, request uses A as wish.
    internal readonly record struct ContactRecord(long Tick, int Scope, string Phase, string Kind,
        Vector3 A, Vector3 B, float Space, float Radius, float Height, int Creatures,
        int Result, long Count, bool CursorAtStart, bool HasPath, int Driving, int FromServer, long Correction, long Frame = -1);

    internal sealed class Scope : IDisposable
    {
        private readonly Scope? _previous = _scope;
        private readonly ContactRecord[]? _entries;
        private int _seen;
        internal int Id { get; }
        internal string Phase { get; set; }

        internal Scope(int id, string phase)
        {
            Id = id;
            Phase = phase;
            if (id != 0) _entries = ArrayPool<ContactRecord>.Shared.Rent(ScopeLimit);
            _scope = this;
        }

        internal void Add(in ContactRecord e)
        {
            if (_entries == null) return;
            if (_seen < ScopeLimit) _entries[_seen] = e;
            _seen++;
        }

        public void Dispose()
        {
            _scope = _previous;
            if (_entries == null) return;
            try
            {
                lock (Gate)
                {
                    var c = StateOfCapture;
                    c.OpenScopes--;
                    // The preflight/step callbacks run on the game thread. If a scope overlaps
                    // another one, discard it whole so commit order cannot reorder timestamps.
                    if (_seen is > 0 and <= ScopeLimit && _entries[_seen - 1].Kind == "identity_changed")
                        c.IdentityChanged = true;
                    if (c.OpenScopes != 0 || _seen > ScopeLimit ||
                        (_seen > 0 && !WithinWindow(c.Start, _entries[_seen - 1].Tick)))
                        c.Window.Reject(_seen);
                    else c.Window.Commit(_entries.AsSpan(0, _seen));
                }
            }
            catch (Exception) { /* Observer failure must not affect movement. */ }
            finally { ArrayPool<ContactRecord>.Shared.Return(_entries, clearArray: true); }
        }
    }

    internal static void Configure(ExtenderLog log)
    {
        bool ok = SelfCheck();
        log.Info(ok ? "NativeContactTrace.SelfCheck: passed" : "NativeContactTrace.SelfCheck: FAILED (capture disabled)");
        if (ok) StateOfCapture.Log = log;
    }

    private static bool WithinWindow(long start, long tick) =>
        start != 0 && tick >= start && tick - start < 12 * Stopwatch.Frequency;

    internal static bool AwaitingRelease =>
        StateOfCapture is { Finished: false, Window: { ContactAt: > 0, ReleaseAt: 0 } };

    internal static void Release(long at)
    {
        try
        {
            lock (Gate)
            {
                var c = StateOfCapture;
                if (!c.Finished && WithinWindow(c.Start, at) && SameWorld(c))
                    c.Window.Release(at);
            }
        }
        catch (Exception) { /* Optional input observation. */ }
    }

    private static bool SameWorld(Capture c)
    {
        IntPtr module = CameraService.Module();
        return module != IntPtr.Zero && new CNWCModule(module).CurrentArea.Ptr == c.Area &&
            CameraService.PlayerCreature() == c.Player;
    }

    private static bool InRegion(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)
        && p.X >= 139f && p.X <= 144f && p.Y >= 43f && p.Y <= 47f && MathF.Abs(p.Z - 4.2f) <= .6f;

    internal static Scope? Begin(CNWCCreature creature, CNWCArea area, string phase, bool arm, Vector3 wish)
    {
        Scope? scope = null;
        try
        {
            lock (Gate)
            {
                var c = StateOfCapture;
                if (c.OpenScopes != 0) return _scope == null ? null : new Scope(0, phase);
                if (c.Finished || c.IdentityChanged || c.Log == null) return null;
                var actor = new CNWCObject(creature.Ptr);
                long now = Stopwatch.GetTimestamp();
                if (c.Start == 0)
                {
                    if (!arm || !InRegion(actor.Position) || actor.AreaPtr != area.Ptr ||
                        CameraService.PlayerCreature() != creature.Ptr ||
                        !area.Resref[..12].SequenceEqual("thepeninsula"u8) || area.Resref[12] != 0)
                        return null;
                    c.Start = now;
                    c.Player = creature.Ptr;
                    c.Area = area.Ptr;
                    c.PlayerId = actor.Id;
                    c.AreaId = area.Id;
                }
                if (creature.Ptr != c.Player || area.Ptr != c.Area ||
                    actor.AreaPtr != c.Area || actor.Id != c.PlayerId || area.Id != c.AreaId)
                {
                    c.IdentityChanged = true;
                    return null;
                }
                if (!WithinWindow(c.Start, now)) return null;
                scope = new Scope(++c.Serial, phase);
                c.OpenScopes++;
            }
            State("begin", creature);
            if (arm) Add(new ContactRecord(Stopwatch.GetTimestamp(), scope.Id, phase, "request", wish, default,
                0, 0, 0, 0, 0, 0, false, false, 0, 0, 0));
        }
        catch (Exception)
        {
            scope?.Dispose();
            return null;
        }
        return scope;
    }

    internal static void Phase(string phase)
    {
        if (_scope is { Id: > 0 } scope) scope.Phase = phase;
    }

    internal static void Note(string kind)
    {
        if (_scope is not { Id: > 0 } scope) return;
        Add(new ContactRecord(Stopwatch.GetTimestamp(), scope.Id, scope.Phase, kind, default, default,
            0, 0, 0, 0, 0, 0, false, false, 0, 0, 0));
    }

    internal static void State(string kind, CNWCCreature creature, int result = 0)
    {
        if (_scope is not { Id: > 0 } scope) return;
        try
        {
            if (creature.Ptr != StateOfCapture.Player) return;
            var actor = new CNWCObject(creature.Ptr);
            if (actor.Id != StateOfCapture.PlayerId) return;
            Add(new ContactRecord(Stopwatch.GetTimestamp(), scope.Id, scope.Phase, kind, actor.Position, creature.DesiredPos,
                0, 0, 0, 0, result, (long)creature.WaypointCount, creature.Waypoints != IntPtr.Zero &&
                creature.WaypointCursor == creature.Waypoints, creature.Waypoints != IntPtr.Zero,
                (int)creature.Driving, (int)creature.PathFromServer, (long)creature.CorrectionMs));
        }
        catch (Exception) { Note("state_unavailable"); }
    }

    internal static void Query(CNWCArea area, IntPtr creature, Vector3 from, Vector3 to, float space,
        float radius, float height, int creatures, int result)
    {
        if (_scope is not { Id: > 0 } scope || creature != StateOfCapture.Player ||
            area.Ptr != StateOfCapture.Area) return;
        Add(new ContactRecord(Stopwatch.GetTimestamp(), scope.Id, scope.Phase, "query", from, to,
            space, radius, height, creatures, result, 0, false, false, 0, 0, 0));
    }

    internal static bool Observing(IntPtr player)
    {
        var c = StateOfCapture;
        return !c.Finished && !c.IdentityChanged && c.Player == player &&
            WithinWindow(c.Start, Stopwatch.GetTimestamp());
    }

    private static void Add(in ContactRecord e) => _scope?.Add(e with { Frame = RenderSnapshot.FrameSeq });

    internal static void Pump()
    {
        try
        {
            var c = StateOfCapture;
            lock (Gate)
            {
                if (c.Finished || c.Start == 0 || c.OpenScopes != 0) return;
                c.IdentityChanged |= !SameWorld(c);
                if (!c.IdentityChanged && WithinWindow(c.Start, Stopwatch.GetTimestamp())) return;
                c.Finished = true;
            }
            var log = c.Log;
            if (log == null) return;
            ContactWindow window = c.Window;
            // The legacy analyzer treats any omitted records as an incomplete session.
            int dropped = window.Omitted + window.Rejected;
            log.Info(FormattableString.Invariant($"[wcs-contact-window] area=thepeninsula contact={window.ContactAt} release={window.ReleaseAt} escape={window.EscapeAt} omitted={window.Omitted} rejected={window.Rejected} identity_changed={c.IdentityChanged}"));
            log.Info(FormattableString.Invariant($"[wcs-contact] BEGIN frequency={Stopwatch.Frequency} start={c.Start} player={c.PlayerId} area={c.AreaId} records={window.Count} dropped={dropped}"));
            int index = 0;
            window.Publish(e => log.Info(FormattableString.Invariant($"[wcs-contact] seq={index++} tick={e.Tick} scope={e.Scope} phase={e.Phase} event={e.Kind} a={e.A.X:R},{e.A.Y:R},{e.A.Z:R} b={e.B.X:R},{e.B.Y:R},{e.B.Z:R} space={e.Space:R} radius={e.Radius:R} height={e.Height:R} creatures={e.Creatures} result={e.Result} count={e.Count} cursor_at_start={e.CursorAtStart} has_path={e.HasPath} driving={e.Driving} server={e.FromServer} correction={e.Correction} frame={e.Frame}")));
            log.Info(FormattableString.Invariant($"[wcs-contact] END records={window.Count} dropped={dropped}"));
        }
        catch (Exception) { /* Incomplete capture is not a verdict. */ }
    }
}
#endif
