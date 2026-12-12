using System;
using CX.Services.Camera;

internal static class CursorReleaseFixture
{
    internal static void Check()
    {
        foreach (int damage in new[] { -1, 0, 1, 2, 3, 4, 5, 6, 255 })
        {
            if (!CursorReleasePolicy.BlocksCapture(true, damage) ||
                CursorReleasePolicy.BlocksCapture(false, damage) != (damage == 5))
                throw new InvalidOperationException("Cursor release policy failed for damage=" + damage);
        }
        Console.WriteLine("EFP_CURSOR_RELEASE_POLICY_PASS");
    }
}
