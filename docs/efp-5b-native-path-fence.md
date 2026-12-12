# EFP-5B — native movement authority: observed path mutation fence

Baseline c03040bfd832f122e0e8c5f414ce7906be5d57b5. Working gameplay
baseline remains 4fcd39fc. Reviewed existing native binary audit
RF-4F.3 and current client/host hooks. The original nwmain.exe is not
mounted for a fresh disassembly. No new address, hook or ABI is assumed.

## Intervention

The active native input filter already executes before UpdateDriveMode
sends DriveControl. It remains unchanged. A native two-point prediction
can be overwritten in the same allocation. StepGuard's one-point
legacy preparation/restore and post-native rewind cannot claim authority
over a newer command solely because the pointer matches.

Preserve the installer entry mutation serial even on clear or failed
readback; successful cursor advance also invalidates the previous stamp.
Keep the same watched scope through the existing bounded release grace,
without maintaining wire association or opening a new watch for release.
Track controller epoch, watch serial, observed mutation and in-flight
writer. An available-to-unavailable or reverse transition also vetoes.

At the legacy pre-write point recheck the fence after native queries.
After the ordinary native walk, suppress both restoration and rewind
when observed mutation has occurred. Recheck again before a post-query
rewind. Reacquire the current client creature pointer at native return.
No new root, waypoint, animation, packet or host writes. No new native
permission, no arbitrary tangent, no guarantee that an unchanged
stamp means an unchanged logical path. Unobserved-to-unobserved retains
legacy fallback. No change to unscoped paths.

## Residual path and native host

This is an actual negative intervention in CX_CAMERA_MOTION_REVIEW,
not a host stop/receipt implementation. It avoids overwriting a newer
native path, even on a collision frame, which may expose an existing
native/visual collision gap rather than masking it by stale rewind.
The native abort merely retires remaining continuations; an ordinary
leg may still advance. A quiet local sample or zero path count is not
host acknowledgment. No host recovery denial or XY-to-Z extrapolation.
The 1500ms existing grace is not extended. Observation is thread-local,
not proof of every writer or allocation lifetime; no assertion that
recovery, wall trapping, animation state or multiplayer is fixed.

## Qualification

Exercise the actual shared fence/lifetime logic in managed and NativeAOT
fixtures, full scene regression and native compilation. No candidate
publication or gameplay request for this isolated foundational change.
Next build positive resource-derived body constraints and a scoped
pre-send/host residual coordination contract. Keep hard eligibility
blockers and legacy fallback until actual native authority is qualified.
