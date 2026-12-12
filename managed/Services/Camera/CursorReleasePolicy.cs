namespace CX.Services.Camera;

/// <summary>Vanilla damagelevels.2da row 5 is dead; unknown or custom rows are not death evidence.
/// A stock modal owns input independently of damage state.</summary>
internal static class CursorReleasePolicy
{
    internal static bool BlocksCapture(bool stockModal, int damageLevel) => stockModal || damageLevel == 5;
}
