# Gameplay issues under review

[Run the comparison](testing.md) · [Trace the implementation](architecture.md)

These reports describe ARCH4. Each ARCH5 result is **unverified in game**.
Keep the body, equipment and camera results separate even when they occur in one frame.

| Symptom | What ARCH5 changes | What would count as a pass |
| --- | --- | --- |
| Diagonal movement stutters against walls | Restores a short axis preference with a fresh probe and adds consecutive decision traces | Slide both directions at a stable pace, leave the wall at its edge, reverse immediately and avoid repeated idle transitions. |
| Body crosses visible walls | Compares sampled body boxes and nearby faces during eligible host movement | No visible penetration during approach, turning or retreat. No trapping at narrow doors or corners. |
| Equipment protrudes through walls | Samples independent attachments separately | Test a long weapon and shield while facing and turning near a wall. Preserve reach, timing and doorway access. |
| View exposes the far side of a wall | Tries a verified bridge from an older eye reference in replay only | The rendered view stays on the correct side during turns, attacks and jumps. A simulated rejoin alone cannot pass this test. |
| NPC or chest name appears through an opaque wall | Checks first-person feedback picks against static triangles from the eye | Hide fully obstructed names. Keep visible targets and open gaps selectable. Test hover separately from Tab and forced actions. |

## How to interpret the ARCH4 observations

The final reported sample had 3,040 accepted owners in 3,110 host updates.
All 3,035 scheduled lines lacked a matching stop window. That does not measure
general mesh availability. The 52 native-blocked slide brackets and zero selected
slides do not establish oscillation or rule out ordinary axis filtering.

Camera replay reported 564 desired and 5,291 unknown results in 5,855 publications,
with zero limited or blocked. At frame 6523 the retained reference was still at
1264. Check reference continuity before attributing a visible failure to a
particular face. Never seed a new clear reference across an unverified crossing.
