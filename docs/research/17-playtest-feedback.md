# Blind playtest feedback research

The [moderator guide](../playtesting.md) turns these findings into the Far Claim workflow. Keenable and TinyFish both retrieved the external sources. Jev verified ten source claims covering moderation, benchmarking, repeat exposure, and the Apple APIs.

## Research

- Use a neutral introduction and observe the participant's own decisions. Keep later build comparisons grounded in similar prompts, measured milestones, time, abandonment, and false success. If a stuck player needs assistance, record what changed in the session. [GOV.UK moderated usability testing](https://www.gov.uk/service-manual/user-research/using-moderated-usability-testing), [GOV.UK usability benchmarking](https://www.gov.uk/service-manual/measuring-success/usability-benchmarking-a-website-or-whole-service)
- Keep first exposure distinct from repeat attempts. A six-person address-book study measured changes in task time and errors on second attempts. In Far Claim, the original player's new result on a copied save demonstrates how the repair behaves after prior exposure. First-time discovery on that candidate requires a fresh participant. [Sauro, repeated-measure results and Table 8](https://measuringu.com/papers/usability_test_training.pdf#page=11)
- Posting to a PID, keeping the user's foreground app, and observing a changed game frame are independently checkable. Apple documents a permission preflight, process-targeted posting, frontmost-app lookup, and single-window capture. The SDK declares `CGEventPostToPid` with a `void` return. The game's response still supplies the receipt. [Apple process-targeted posting](https://developer.apple.com/documentation/coregraphics/cgevent/posttopid(_:).md), [Apple event access](https://developer.apple.com/documentation/coregraphics/cgpreflightposteventaccess().md), [Apple frontmost app](https://developer.apple.com/documentation/appkit/nsworkspace/frontmostapplication.md), [Apple single-window capture](https://developer.apple.com/documentation/screencapturekit/sccontentfilter/init(desktopindependentwindow:).md)
- The scenario inspector reports the generation it loaded, deterministic state digest, progression totals, and historical ratification. The timeline is still needed to attribute player actions, explain a missing observation, and establish whether the player reached a milestone unaided. [Inspector entry point](../../tests/FarClaim.Scenarios/Program.cs#L99)

## Project trial

| Exercise | Verified outcome |
| --- | --- |
| Initial blind run and repaired continuation | Build `beb4442` reached the station at tick 20,545 with 20 t collected and zero sold. The same player sold the first 20 t for 401 CR using the repaired build and a copy of that save. The later continuation checkpoint at tick 95,590 had 51 t sold and 1,169 t delivered by crews. Both checkpoints report `ratified: false`. |
| Uncertain input | The original sale attempts produced no visible sale receipt and the hold remained full. The successful retry had two independent visible effects, an empty hold and the matching credit increase. |
| Focus-preserving input | The agent measured the same frontmost application immediately before and after a PID-targeted Enter press and release. The selected Tern changed from 0/2 to 2/2 crew and the game confirmed an 84 CR hire. |
| Damaged scratch primary | The read-only inspector declared the backup and returned the same state digest as the original checkpoint. Hashes preserved the contents of both scratch save files. |
| Positive ratification control | The inspector recognized the known scripted win at tick 77,633. That positive case retained its automated provenance. |
| Build identity and disclosure | The candidate archives had distinct checksums. The process launcher could be byte-identical between revisions, so the trial recorded the actual game assembly hashes as well. The `974b812` archive passed integrity and content checks with a neutral prompt and an empty save slot. |

The trial tested participant-only delivery, checkpoint inspection without writes, and the distinction between the original blockage and the repaired outcome. Foreground identity was measured for the Tern hire. Fresh unfamiliar confirmation and a full independent human debrief remain separate acceptance work.
