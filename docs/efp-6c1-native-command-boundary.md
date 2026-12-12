# EFP-6C.1 — pre-transmission command observation contract

Baseline 6c5568ee0cee1c0c3e2a9758b8cc8184ecef232f, EFP-6B offline qualified. Protected gameplay EFP-5D.

Reopened RF-4F.3 native refusal/reconciliation and EFP-5B audit;
no fresh executable disassembly. UpdateDriveMode sends DriveControl
before local DrivePlayer (6f26ee vs 6f27be in audited Windows build).
The existing M11 effective-key rewrite before UpdateDriveMode is the
future coordination boundary. DriveControl is an observation seam,
not a standalone suppression hook: prediction may still proceed if
a send is suppressed. Do not change its arguments or return behavior.

Add a synchronous thread-local observation around the existing original
UpdateDriveMode invocation after temporary key preparation. Bind the
current internal client app, actor/area handles and IDs, controller
epoch, input serial, thread, effective mask, intent, path fence and
walk readback. Compare again immediately before forwarding existing
DriveControl. Separate mismatch, unknown path, in-flight writer,
native takeover, path change, stopped intent and matched active input.
The return distinguishes no observed attempt, one matched attempt
and unresolved attempts; send timestamp change is independent and not
a receipt. Nested calls revoke the old association, and finally cancels
unconsumed tokens. No cross-thread association, no retained pointer
dereference after identity change. A matched attempt is not ownership
of every native writer or route. Existing wire/delivery correlation
is unchanged, including its own limits.

Separate 128-row log budget; no new hooks, scene scans, motion writes,
packet edits, aborts or authorization. Capture failure leaves native
behavior intact. Existing legacy input/filter/restore/rewind policy
remains. Actual runtime observation cost and hook order unqualified.

Next EFP-6C.2: correlate committed host action and path retirement,
including residual movement, abort and reconciliation; never equate
zero local count or timeout with stop acknowledgement. All seven hard
eligibility blockers remain mandatory. No gameplay package.
