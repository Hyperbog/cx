using System;
using System.Runtime.InteropServices;
using CX.Framework;

namespace CX.Services.Camera;

/// <summary>Checkpoint 2.0 registration only. A saved request is not a grant of runtime authority.</summary>
internal static class EfpKnobs
{
    internal static readonly KnobGroup G;
    internal static readonly Knob<bool> Enabled;

    static EfpKnobs()
    {
        G = KnobGroup.Declare("efp", "Camera", "Enhanced First Person",
            master: "Request Enhanced First Person",
            masterHelp: "Reserved for optional EFP integration. Gameplay remains unavailable until native qualification passes. Existing camera settings are unchanged.",
            masterDefault: false,
            order: 320);
        Enabled = G.Master!;
        Enabled.Disabled = true;
        G.Status = G.PanelStatus = StatusText;
    }

    private static string StatusText() => RustHost.EfpRegistration(Enabled.V) switch
    {
        0 => "EFP disabled. Native integration is not yet qualified.",
        1 => "EFP unavailable on this platform. Gameplay remains disabled.",
        2 => "EFP requested, but native integration is not yet qualified. Gameplay remains disabled.",
        _ => "EFP unavailable: unknown registration status. Gameplay remains disabled.",
    };

    internal static void SelfCheck(ExtenderLog log)
    {
        var check = new Checker(log);
        check.Expect(KnobGroup.Find("efp.enabled") == Enabled && G.Master == Enabled
            && !Enabled.Default && Enabled.Disabled && Enabled.Changed == null
            && Enabled.ServerHold == ServerHoldPolicy.Deny,
            "EFP is a default-off, disabled, local-only registration with no change callback");
        check.Expect(G.PanelStatus != null && G.Status != null, "EFP registration has status surfaces");
        byte expected = OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? (byte)2 : (byte)1;
        check.Expect(RustHost.EfpRegistration(false) == 0 && RustHost.EfpRegistration(true) == expected,
            "EFP ABI reports only refusal states without editing any knob");
        log.Info(check.Ok ? "EfpKnobs.SelfCheck: passed" : "EfpKnobs.SelfCheck: FAILED");
    }
}
