# First-person architecture at ARCH5

[Candidate record](testing.md) · [Open issues](issues.md) · [History](history.md)

## Who decides what happens?

| Question | Code | Boundary |
| --- | --- | --- |
| Which keys should drive movement? | [CameraDriveService](../../managed/Services/Camera/CameraDriveService.cs) and [GroundInputPolicy](../../managed/Services/Camera/GroundInputPolicy.cs) | Filter requested components using fresh probes. Unknown results return control to native handling. |
| Where did the character actually move? | [Host observation](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.Rc3.cs) and [prediction review](../../managed/Services/WorldCollision/Rc3PredictionReview.cs) | The game resolves movement. An input association alone cannot prove delivery. Host veto and prediction replacement stay disabled. |
| Which geometry was sampled? | [Wall guard](../../managed/Services/WorldCollision/ReleaseWallGuard.cs) and [inventory review](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.Arch5.cs) | A client stop record and an independent snapshot answer different questions. Neither certifies complete coverage. |
| Can a previous eye pose be reached safely? | [Eye replay](../../managed/Services/WorldCollision/CameraEyeReplay.cs) | A verified bridge can rejoin the simulation only. Keep the live camera and its history unchanged by replay. |
| Is a picked object visible? | [Feedback callers](../../managed/Services/Camera/MouseLookService.cs), [scene hit](../../managed/Alloy/Seam/SeamHit.cs) and [hit test](../../managed/Alloy/Db/HitTest.cs) | Native first-person feedback picks share a visibility filter with feedback clicks. Leave general picking alone. |

## Follow a movement decision

1. Record the requested forward and side components. With unchanged input and a stable
   heading, an ordinary selected axis can be preferred for 80 ms. Probe it again every
   update. A contact tangent has a separate selection path.
2. Compare the selected drive command, heading, prediction, actual host displacement,
   correction timer and animation across consecutive inputs. A gap breaks the sequence.
3. For a missing contact window, check whether a qualifying non-overlap stop occurred,
   whether the receipt was published and when it was revoked. A blocked slide bracket
   alone does not publish a stop. Review the independent inventory separately.
4. Distinguish direct body parts, composed pieces, independent attachments and the eye.
   An attachment sample alone cannot identify a particular equipment slot. A clear
   sample provides no evidence about unsampled geometry.

## Follow a hover decision

Start with the hostile or non-hostile feedback caller. Check the scene segment or
camera pixel path, the followed body and the winning part. The occlusion test casts
from the eye toward the target against opaque static triangles in both directions.
A bounding box alone cannot establish that a doorway is blocked. Check
[Tab targeting](../../managed/Services/Camera/TabTargetService.cs) separately when a
name persists after the feedback pick disappears.

See the [observation reference](../efp-active-action-observation.md) for counter
definitions, sample limits and replay requirements.
