# EFP-6C.2 — observed stop window and residual native motion

Baseline f6f2341568f36fe9efc4b9d193de7575e237ee53. Protected gameplay EFP-5D.
Reopened RF-4F.3 refusal/reconciliation and lifetime audits; no fresh
binary disassembly. Abort only zeros action continuation count on its
matching branch, not an immediate stop. AI return precedes dispatch
cleanup. Result 3 may follow displacement/recovery or door side effects.
Empty client count, idle animation, elapsed grace and same-address path
do not establish host retirement or acknowledgment.

Track a stop intent only after a same-key, same-watch active input,
within existing release grace. Immutable ticket is keyed by prior
active input, first stopped input, controller epoch and watch.
Repeated stopped input does not extend the 1500 ms observation window.
Resume, changed scope, missing grace or revocation removes publication.
No action pointer is retained. Host observer captures the ticket at
entry within existing controller-scoped AI call and checks the same
publication, fresh local scope and controller/area after return.
Calls spanning a new stop or resume are not paired. Log result and
root endpoints, not trajectory or action queue cleanup. No receipt.

Client records pending/quiet/native takeover/unknown plus path fence,
animation and walk-boundary evidence; when available preserve actual
native walk endpoints separately from final legacy-edited state.
Outside-input walk is associated with stop window, not an exact input
command. A separate 128-row cap bounds logging; silence is unknown.
No new abort hook or action-field read, no exact abort delivery,
replication sequencing, total host queue visibility or safe residual
distance proof. Those remain activation blockers, not solved by CI.
Existing native calls, path lifetime and all legacy edits unchanged.
No new runtime enforcement. Next CI; then contact-constrained reference
policy with explicit unknown and residual retirement gates.
