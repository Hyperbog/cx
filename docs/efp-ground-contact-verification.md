# Enhanced First Person movement verification

## Source and capture

Both changes start from the Windows main commit `fe17c6d6afca11e5f4d236cf085b125c36766df2`, tree `5d06a155eb9e5bd8658eacc357fb6717b9abdafc`. The uploaded gameplay capture identifies that build and has SHA-256 `e8a5af290c22b078c0e76ab9a05d9a1ed474403433b903384244b249cd57d28c`. It records 22 jumps, 19 ordinary landings, two native slope aborts and one unverified contact abort. It predates both corrections.

## Grounded keyboard collision

The log contains 12 sampled refusals while driving at ground level. Four start at (139.124, 60.553, 4.000) and attempt 2.7–3.6 cm of travel. It records desired positions and a binary sweep result. It does not identify the obstacle or establish what an individual rendered frame displayed.

In the original step guard, native walking ran first. A refused step restored both the desired waypoint position and the interpolated actor to the old desired position. Those starting positions can differ. Commit `036a2190` snapshots the two origins independently. For a local, single-waypoint keyboard prediction, it tests a straight prefix first. At contact on a level path it tests both angular directions and scales the selected direction by the requested tangential component. Ambiguous head-on contact stops. The engine still supplies the gait, collision dimensions, door and creature verdicts and native ground projection. On an inclined path only a verified straight prefix is eligible for redirection.

The GroundSlide self-check covers a straight wall, an oblique wall, a corner, two creature radii, reversal clearance and approaching contact before sliding. A separate 80-step fixture on a 45-degree wall started with 3 cm of perpendicular clearance. The first step advanced 4.219 cm straight forward. Subsequent steps accumulated 5.616 m along the wall, with no backward or penetrating step. This fixture does not model native drive restarts, moving NPCs or animation interpolation.

## Airborne terrain

| Capture | Evidence | Expected decision under local authority and walkable material |
| --- | --- | --- |
| Dump 1, step 70 | Native Z was 0.748319 m above the verified floor and within 0.011997 m of airborne Z. The previous native floor lay 0.033823 m away on the same flat triangle. | Retain the previous floor. No new floor or immediate actor write. |
| Dump 2, steps 1–23 | The jump started 327 ms after the last abort. The first observed triangle was 0.257935 m below takeoff. By step 23 the accepted ground was 0.638366 m above the observed flat surface. | Keep the final slope refusal. During the previous flight's bounded recovery window, defer a retry over the same observed abort face when native Z is still above it. The walkmesh at the precise launch XY was not sampled in this capture. |
| Dump 3, step 165 | The native actor and mesh agree at 1.759129 m. The prior native support was 1.779675 m. The measured travel in Y was +0.041092 m and the face slopes down 0.5 m per metre in Y. | Confirm descending contact. The signed plane predicts the observed −0.020546 m height change. |

The new continuity exception requires both probed endpoints to lie on the same scene, part, triangle and material within 0.05 m horizontally. The previous native support must agree with the prior hit and the signed plane prediction must agree with the current hit within 0.001 m. Local actor and area ownership, live walkable material, a valid upward normal and the existing guard-refusal checks still apply. Distinct adjacent triangles use the previous rules. A retry check expires 1.35 s after the original launch and consumes only the new press. It performs no position write.

## Verification and remaining gameplay checks

The managed checks can be exercised from the repository self-check entry points. `StepGuardService.Initialize` runs GroundSlide. `JumpWalkBridgeService.Initialize` configures JumpPositionService and runs JumpGroundValidation. The terrain self-check contains the recorded terminal cases plus negative cases for disconnected support, server authority, material, refusal, invalid distances and incorrect slope direction.

Replaying all 258 captured walk samples through the compiled classifier with local authority and walkable material supplied as inputs changed two decisions. Rows 1/70 and 3/165 took the branches above. All 23 samples of dump 2 kept the original classifier decision. The separate retry fixture uses the captured launch position and the flat surface height from the first walk, 1.6 mm away. Captured callbacks cannot predict later frames of a corrected flight. The earlier handoff's external 24-case suite is absent from this checkout.

Managed Release builds used .NET SDK 10.0.401. Run the following from the CX repository root to reproduce the compile checks.

```sh
dotnet build managed/cx_managed.csproj -c Release -r linux-x64 -p:PublishAot=false -p:SelfContained=false
dotnet build managed/cx_managed.csproj -c Release -r win-x64 -p:PublishAot=false -p:SelfContained=false
```

Both builds reported 150 warnings and zero errors. The ground slide, step guard, keyboard drive, camera, camera settings, terrain and skeletal pose self-checks passed against the managed library. Ballistic height and velocity matched the analytical trajectory at 30, 60, 144 and 240 Hz. A 288-frame replay from this capture and a 289-frame replay from build `159e7a9f` put the eye and actor apex on the same frame. These were off-device checks. Windows NativeAOT, synchronized combat in the client and visible rebound on a moving NPC remain live verification items.

Repository gates were run on the supplied commit and again on the combined corrections. Both runs failed the same seven gates with identical output: comments, doc-stack, knob-effect, knob-spec-rows, piece-links, statics and workflows. The workflows gate reported missing actionlint, shellcheck and zizmor. The live harness reported a missing NWN installation and staged client.

For live acceptance, use the same character and area first and record the build ID in the log. Approach an NPC and a wall head-on, hold forward, then steer obliquely, release and reverse. Repeat with a moving NPC, an inside corner, a closed and open door and a solid placeable. Cover walk and run, different creature sizes and normal and low frame rates. Check `[m11slide]` predicted, actual and accepted positions together with footage. A direct hit should hold the actor still, oblique input should travel along the contact, and release or reversal should take effect immediately. Verify combat animation and first-person camera framing while touching an obstacle.

On the original flat and downhill routes, inspect `terrain_echo_rejected`, `terrain_contact_confirmed`, `terrain_relaunch_deferred` and the `validation` field in any new failure dump. Verify that normal launches still take off, downhill landings retain native XY, and a refused step or unverified layer cannot create a landing. Repeat across stairs, stacked floors and an area transition. Windows NativeAOT and in-game runs require the native toolchain and a game installation.
