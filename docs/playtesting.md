# Blind veteran playtest

Give the participant a fresh Apple Silicon playtest archive without this guide, developer notes, verification screenshots, or known campaign routes. Recruit an unaffiliated veteran of space sandboxes or logistics games who has never seen Far Claim. Ask them to play a new campaign as they normally would. The game’s own help is available throughout. Ask about team size and development background only after collecting their first impression of production quality.

## Run the session

- Ask permission separately before recording the game window, audio, or inputs. Participation can proceed with a written record of observations. Let the participant decline sharing their local save or recording.
- Record an anonymous participant label, build revision, hardware, screen size, input device, and relevant accessibility settings. Keep the prompt neutral and let them play over multiple sittings if needed. Use the same extracted folder to resume.
- Keep a private timeline. Note elapsed real time, the first asteroid and sale, first fitting they chose, first successful crew delivery, a meaningful investment, a supply interruption or battle, and final ratification. Record failed attempts, repeated work, dead time and points when they might have quit. Capture the player’s explanation of what happened before supplying an interpretation.
- Avoid hints during the unaided portion. If the participant wants to stop and asks for help, record the timestamp, what they were doing and the assistance given. Keep the unaided and assisted evidence identifiable.

## Retest and continue

- Keep the original screenshots, timeline, and closed save generations together with the exact build revision, archive checksum, and evidence type. Record the game binary and assembly hashes when verifying a local extraction. Use observed responses to distinguish an interface failure, an unclear outcome, and a failed in-game decision.
- Link each finding to its reproduction, repair revision, and visible before-and-after outcomes. Retest the repair in a separate candidate extraction with a copy of the original save. Keep the participant's original run and the repaired continuation in the timeline. Use a fresh participant and empty slot to check first-time discovery on the candidate.
- Label outcomes as observed, corroborated by the save, uncertain, or missing. Mark assistance where it affects a milestone. A saved result can prove a state such as a ratified corridor. An ordered observation record establishes how the player got there.

## Operate in the background

- Check that the host allows process-targeted events. Confirm the intended executable, PID, named game window, and canvas bounds before sending a bounded key or pointer action. Pair the press and release, and observe the frontmost app before and after. Stop posting events when the target, geometry, permissions, or foreground situation is uncertain. Re-establish the exact target before resuming and preserve the user's control of the desktop.
- Verify a fresh game response after input. A successful event-post call can arrive without an observable action. Before repeating an uncertain operation, inspect the current game state for evidence that it already applied. This is especially important for trades, hiring, orders, and helm transfers.

## Moderate an agent with a virtual controller

An agent participant plays a playtest build without the desktop. Set [`FAR_CLAIM_VIRTUAL_PAD`](reference.md#FAR_CLAIM_VIRTUAL_PAD) to an empty folder before launch. The game hides its window, plays no sound and ignores the keyboard and mouse. It reads one command at a time from `inbox/` and writes a screenshot and result to `outbox/`, holding the campaign still between commands. Give the participant `scripts/virtual_pad.py` as their controller. Its `--why` note goes to `history.jsonl` with each command for the moderator timeline. A release build refuses the variable rather than opening a visible game.

The [feedback loop research](research/17-playtest-feedback.md) records the sources and trial evidence behind these checks.

## Debrief in order

1. Ask for their overall impression in their own words and what they think produced that impression. Then ask how the production quality felt beside games they know, before revealing the team.
2. Ask them to explain one meaningful choice early, one after delegation, and one during a shortage, battle or claim defense. Ask what they could tell from the game at the time and what they learned later.
3. Ask when they felt in control, when they had to fight the controls, which sounds and visual cues they used, and whether any required detail was too crowded or hidden.
4. Ask where they would have quit if playing alone, what would have brought them back, and whether they would voluntarily play again. Keep the answers in their own words, including caveats.

## Review the evidence

With the participant’s permission, keep their final primary and backup files together. The core reader below reports which generation loaded, a deterministic state digest, current corridor and fleet size, career totals, and the historical ratification flag. Run it on a copy of the returned save after the game closes. It reads without publishing a generation.

```sh
dotnet run -c Release --project tests/FarClaim.Scenarios -- --inspect-playtest-save "/path/to/Playtest Progress/campaign.save.json"
```

Record a finished unaided run only when the saved result and observed campaign agree, from first asteroid through ratification. Use the timeline and debrief to judge pacing, control, immersion, strategic understanding and the blind production-quality impression. A partially completed or assisted run can expose useful defects. The full quality gate still needs evidence from a complete unaided run. Keep automated and persona-based checks as separate evidence.
