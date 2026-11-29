#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using static CX.Services.WorldCollision.NativeContactTrace;

namespace CX.Services.WorldCollision;

// Five fixed budgets keep a noisy approach or held key from filling the escape buffer.
internal sealed class ContactWindow
{
    private readonly Section _approach = new(768, rolling: true);
    private readonly Section _contact = new(768);
    private readonly Section _hold = new(768, rolling: true);
    private readonly Section _release = new(768);
    private readonly Section _escape = new(1024);

    internal long ContactAt { get; private set; }
    internal long ReleaseAt { get; private set; }
    internal long EscapeAt { get; private set; }
    internal int Rejected { get; private set; }
    internal int Count => _approach.Count + _contact.Count + _hold.Count + _release.Count + _escape.Count;
    internal int Omitted => _approach.Omitted + _contact.Omitted + _hold.Omitted + _release.Omitted + _escape.Omitted;

    internal void Release(long tick)
    {
        if (ContactAt != 0 && ReleaseAt == 0) ReleaseAt = tick;
    }

    internal void Reject(int records) => Rejected += records;

    internal void Commit(ReadOnlySpan<ContactRecord> scope)
    {
        if (scope.IsEmpty) return;
        ref readonly ContactRecord first = ref scope[0];
        string last = scope[^1].Kind;
        bool preflight = first.Phase == "keyboard_preflight";
        bool terminal = preflight ? last is "preflight_allowed" or "preflight_refused" :
            last is "accepted" or "rollback" or "identity_changed" or "server_takeover_no_query" or "no_post_step_query";
        if (first.Kind != "begin" || !terminal)
        {
            Reject(scope.Length);
            return;
        }

        // Selection by the saved route only. This is a recording trigger, not a collision verdict.
        Vector3 root = first.A;
        bool near = root.X is >= 140f and <= 143.22f && root.Y is >= 43.9f and <= 44.25f &&
            Math.Abs(root.Z - 4.2f) <= .1f;
        if (near)
        {
            bool request = preflight && scope.Length >= 4 && scope[1].Kind == "request";
            if (ContactAt == 0 &&
                (last == "rollback" || (request && scope[1].A.Y < -.001f &&
                    scope[2].Kind == "query" && scope[2].Result != 1)))
                ContactAt = first.Tick;
            if (ContactAt != 0 && EscapeAt == 0 && request && scope[1].A.Y > .001f)
                EscapeAt = first.Tick;
        }

        Section destination;
        if (EscapeAt != 0) destination = _escape;
        else if (ReleaseAt != 0) destination = _release;
        else if (ContactAt == 0) destination = _approach;
        else if (_contact.Fits(scope.Length) && _hold.Count == 0) destination = _contact;
        else destination = _hold;
        destination.Append(scope);
    }

    internal void Publish(Action<ContactRecord> emit)
    {
        _approach.Publish(emit);
        _contact.Publish(emit);
        _hold.Publish(emit);
        _release.Publish(emit);
        _escape.Publish(emit);
    }

    private sealed class Section(int capacity, bool rolling = false)
    {
        private readonly ContactRecord[] _entries = new ContactRecord[capacity];
        private int _head;
        internal int Count { get; private set; }
        internal int Omitted { get; private set; }
        internal bool Fits(int count) => count <= _entries.Length - Count;

        internal void Append(ReadOnlySpan<ContactRecord> scope)
        {
            while (rolling && Count > 0 && !Fits(scope.Length))
            {
                int evicted = _entries[_head].Scope;
                do
                {
                    _head = (_head + 1) % _entries.Length;
                    Count--;
                    Omitted++;
                } while (Count > 0 && _entries[_head].Scope == evicted);
            }
            if (!Fits(scope.Length))
            {
                Omitted += scope.Length;
                return;
            }
            foreach (ref readonly ContactRecord e in scope)
            {
                _entries[(_head + Count) % _entries.Length] = e;
                Count++;
            }
        }

        internal void Publish(Action<ContactRecord> emit)
        {
            for (int i = 0; i < Count; i++) emit(_entries[(_head + i) % _entries.Length]);
        }
    }
}
#endif
