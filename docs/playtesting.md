# Blind veteran playtest

Give the participant a fresh Apple Silicon playtest archive without this guide, developer notes, verification screenshots, or known campaign routes. Recruit an unaffiliated veteran of space sandboxes or logistics games who has never seen Far Claim. Ask them to play a new campaign as they normally would. The game’s own help is available throughout. Ask about team size and development background only after collecting their first impression of production quality.

## Run the session

- Ask permission separately before recording the game window, audio, or inputs. Participation can proceed with a written record of observations. Let the participant decline sharing their local save or recording.
- Record an anonymous participant label, build revision, hardware, screen size, input device, and relevant accessibility settings. Keep the prompt neutral and let them play over multiple sittings if needed. Use the same extracted folder to resume.
- Keep a private timeline. Note elapsed real time, the first asteroid and sale, first fitting they chose, first successful crew delivery, a meaningful investment, a supply interruption or battle, and final ratification. Record failed attempts, repeated work, dead time and points when they might have quit. Capture the player’s explanation of what happened before supplying an interpretation.
- Avoid hints during the unaided portion. If the participant wants to stop and asks for help, record the timestamp, what they were doing and the assistance given. Keep the unaided and assisted evidence identifiable.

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
