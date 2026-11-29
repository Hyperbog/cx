#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal static partial class NativeContactTrace
{
    // A busy approach and held input fill several budgets before one complete reverse movement.
    internal static bool SelfCheck()
    {
        long start = Stopwatch.Frequency;
        if (!WithinWindow(start, start) || WithinWindow(start, start - 1) ||
            WithinWindow(start, start + 12 * Stopwatch.Frequency) ||
            !InRegion(new(141.007f, 46.654f, 4.2f)) || InRegion(new(float.NaN, 44.1f, 4.2f)))
            return false;

        var window = new ContactWindow();
        Vector3 near = new(141.7f, 44.11f, 4.2f), far = new(141.7f, 46.3f, 4.2f);
        for (int i = 1; i <= 400; i++) Preflight(window, i, far, -.10f, 0);
        Preflight(window, 401, near, -.10f, 0);
        for (int i = 402; i <= 1000; i++) Preflight(window, i, near, -.10f, 0);
        window.Release(1001);
        for (int i = 1002; i <= 1400; i++) Preflight(window, i, near, -.10f, 0);
        Preflight(window, 1401, near, .10f, 1);

        // An incomplete scope is omitted as a unit. The emitted history contains only full four-record groups.
        window.Commit(new[] { Fixture(1402, near) });
        var output = new List<ContactRecord>();
        window.Publish(output.Add);
        if (window.ContactAt != 401 || window.ReleaseAt != 1001 || window.EscapeAt != 1401 ||
            window.Rejected != 1 || output.Count != 3076 || window.Omitted != 2524 ||
            output[0].Scope != 209 || output[768].Scope != 401 || output[^1].Scope != 1401)
            return false;
        for (int i = 0; i < output.Count; i += 4)
            if (output[i].Kind != "begin" || output[i + 1].Scope != output[i].Scope ||
                output[i + 2].Scope != output[i].Scope || output[i + 3].Scope != output[i].Scope ||
                (i > 0 && output[i].Scope <= output[i - 1].Scope)) return false;

        // An outward request can arrive with no intervening key release.
        var direct = new ContactWindow();
        Preflight(direct, 1, near, -.1f, 0);
        Preflight(direct, 2, near, .1f, 1);
        return direct.ContactAt == 1 && direct.ReleaseAt == 0 && direct.EscapeAt == 2;
    }

    private static ContactRecord Fixture(int scope, Vector3 root) => new(scope, scope, "keyboard_preflight", "begin",
        root, root, 0, 0, 0, 0, 0, 1, true, true, 1, 0, 0);

    private static void Preflight(ContactWindow target, int scope, Vector3 root, float wishY, int result)
    {
        ContactRecord row = Fixture(scope, root);
        target.Commit(new[] { row, row with { Kind = "request", A = new(0, wishY, 0) },
            row with { Kind = "query", Result = result },
            row with { Kind = result == 1 ? "preflight_allowed" : "preflight_refused" } });
    }
}
#endif
