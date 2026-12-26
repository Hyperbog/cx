# EFP compatibility checkpoint 1.2

Pins: upstream `37f4c08f1912fd407c70563e30290b49d00329ce`, historical EFP
`5ef22ebd3976d40d2293524a857cdcf4de852f7d`, baseline build `4cd4fe2174f005b7f11b7ff7e3794d7b8029fb6c`.

The isolated cx_core::efp module has no host callers. There are no settings,
FFI exports, native hooks, symbol reads, installs or gameplay changes.

| Responsibility | Owner retained | EFP boundary |
| --- | --- | --- |
| Input, focus, cursor and crosshair | cx_host camera mouse-look / Action Camera | No new input hooks |
| Movement intent and submission | upstream drive / step guard; engine accepts movement | Pure math only, no command submission |
| Camera solve and publication | upstream camera service | Symmetric lens calculation only |
| CBMS and jump | game movement and combat authority | Historical formula, copied values; no native adapter yet |
| Animation and scene visibility | upstream pose and renderer | No pose writes, filters or draw changes |
| Targeting, feedback and collision | engine and upstream picking/geometry | No override or veto |
| Assets | existing Mod & Asset Manager | No new native code loader |

Scope is a conservative proposal: local opt-in, verified target Windows build
and symbols, single player, policy permission, driving mode, upstream Action
Camera active, world input available and verified identity. All default false.
These are caller-supplied facts, not a live verification mechanism. Future
adapters must observe scope loss and clear cached values; no unobserved
transition can be proven here. No native owner normalization is implemented.

Historical parity: fixed independent vectors from checkpoint 1.1 cover the
formula in F managed/Services/Camera/JumpPhysics/CbmsProfile.cs and the
2000 ms freshness rule in F EmbeddedHostDriveTrace.Cbms.cs. Integer floor
preserves negative odd ability modifiers; class sum is widened to reject
overflow. The native input rate is assumed to already contain native bonuses.
One calculation is not proof against duplicate application in a live hook.

The lens uses upstream no_std scalar math, with refusal for invalid or
degenerate inputs. It is not a port of CameraProjectionTransitionFixture
(matrix paths, swept envelopes and geometry coverage remain future work).
CameraLifetimeFixture concerns a separate single-consumption scene receipt;
the CBMS cache tests do not claim parity with that fixture.

Run the branch-only CI on Linux and Windows: cargo check --release --lib and
cargo test -p cx_core using the locked workspace and Rust 1.95.0. This does
not build the Windows extender, run Verus/Miri or qualify native game symbols.
A successful core run is required before reviewing the next checkpoint.
No packaging, install or gameplay activation is authorized here.

## Checkpoint 2.0: registration only

The 1.2 section above records the earlier implementation, not current
registration state. CameraKnobs now declares one additional settings group
(`efp`, Camera / Enhanced First Person) using the existing KnobGroup system.
The `efp.enabled` preference defaults false, has no change callback or
server hold permission, and its settings row is disabled. The preference is
only a request: even a pre-existing true value or chat/config edit cannot
enable gameplay. No other preferences are migrated or changed.

The only new ABI query, cxrs_efp_registration, takes a byte and returns a
read-only Rust registration verdict: 0 off, 1 unsupported platform, 2 native
unqualified. Every nonzero request is treated as a request and is refused;
there is no Ready code in this checkpoint. An unknown response is displayed
as unavailable. The platform predicate is compiled for Windows x64; it
does not assert that the game build or EFP-specific symbols have passed
validation. The existing ServiceHost build gate is left intact.

CameraKnobs.SelfCheck checks registration metadata and calls the ABI with
both requested and unrequested values without writing settings. Rust core
and FFI tests check refusal states. No new service, hook, frame callback,
engine memory access, camera publication, movement submission, renderer
filter or gameplay consumer exists.

The Mod & Asset Manager continues to manage resources only. EFP appears in
the existing Camera settings, not as a mountable asset package; a future
built-in feature surface may expose its status, separately from resource
priority and native code. No manifest or dummy asset package is added.

CI qualifies the core on both platforms, adds targeted FFI tests, and
compiles the Windows extender with the pinned baseline build procedure.
The build script stages a zip on the ephemeral runner; no package is
uploaded, released, installed or provided to the player. Compilation
does not constitute execution of the managed self-check or native symbol
qualification. Native witnesses and the first camera consumer remain
a separate checkpoint requiring review and explicit approval.

## Checkpoint 2.1: Windows-only development mandate

As of 2026-12-26, the exclusive target until EFP completion is Windows x64.
All earlier cross-platform qualification language above is historical, not a
current requirement. Do not add Linux-specific EFP code, run Linux builds
or tests, or schedule Linux qualification. Keep inherited upstream Linux
code and workflows intact; do not remove unrelated upstream functionality.
The EFP branch workflow uses Windows runners only. Documentation-only
changes no longer trigger compilation. Do not change game installations
or enable gameplay without a separately approved checkpoint.

Windows evidence for checkpoint 2.0, commit f7556f950d3a81e1ac7450aa2b1c6a35e0c9aae1,
Actions run 51913559736: release library check passed; 1836 core unit tests,
8 EFP integration tests, 5 additional upstream tests and 1 targeted FFI test
passed. NativeAOT Windows extender compiled and linked. The native symbol
check was skipped because nwmain.exe was unavailable on CI. No managed
runtime self-check or gameplay validation is claimed. The workflow-only
change at 8d9aeaa5e4a8a78034e923ab43615646604b2143 does not alter executable
source.
