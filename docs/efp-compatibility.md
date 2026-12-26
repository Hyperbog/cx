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
