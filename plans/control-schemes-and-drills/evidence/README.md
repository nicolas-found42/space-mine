# Control schemes and drills verification

The [plan](../plan.md) describes the intended release. These checks cover the automated paths below. Human playtesting and medal calibration remain open.

## Reproduce the checks

Run from the repository root with .NET 10 and OpenGL.

```sh
run=$(mktemp -d)
dotnet build -m:1 -c Release --disable-build-servers
dotnet run --no-build -c Release --project tests/FarClaim.Scenarios
dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/desktop"
FAR_CLAIM_HELM_CAPTURE=1 dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/helm"
FAR_CLAIM_CAPTURE_SIZE=1280x720 FAR_CLAIM_EXPEDITION_CAPTURE=1 dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/expedition"
```

| Check | Observed result |
| --- | --- |
| Release build and core scenarios | Zero warnings or errors. All 184 scenarios passed. |
| Desktop | 23,853 labels passed the contrast check. The lowest measured ratio was 4.84 to 1. |
| Helm | 7,073 labels passed the contrast check. The probe cycled the pad preset, saved and reloaded the button map, restored Classic from Custom, and checked PlayStation face and trigger labels. |
| Expedition | 5,896 labels passed the contrast check. Bulk cut earned gold without changing the campaign digest or save generation count. The probe opened the picker directly, selected Keyboard + mouse and opened Ship physics; A strafed with the cursor at rest and moving the pointer engaged aim. |
| All drill objectives | The catalog probe ran all 20 drills through their real objective predicates. Best time and medal also round-tripped through a temporary profile file. |

The [original range](practice-main.png) on `1657dc9` and the [Mining tab](practice-mining.png) show the same expedition checkpoint at 1280 × 720. The original awarded 20 points for mining. The new range records the time to extract 20 tons.

## Drill review checks

A desktop probe compared `40426ab` with the review fixes at 1280 × 720. It used a fresh practice campaign for each drill and verified that the original campaign digest was restored. These checks used simulated input and setup fixtures.

| Drill | Before | After |
| --- | --- | --- |
| Slalom | Visiting the five gates in order never finished the drill. | Placing the ship 38 units from gates 2, 1, 1, 3, 4, 5, 2, 3, 4, 5 finished only on the last visit. |
| Boarding | A disabled hostile rig 190 units away qualified for boarding, but the [cockpit lacked Board](boarding-before.png). | The [Board action appeared alongside the timer](boarding-final.png). Selecting it started a boarding party and completed the drill. |
| Sell loop | F4 stayed in the cockpit. | F4 opened Station. Sell Hold followed by undocking completed the drill. |
| Refit | One idle tick awarded gold. | The drill stayed active until installing a Spindle torch for 222 credits. |
| First crew order | Station was blocked and the miner cost more than the starting balance. | The practice budget covered a Kestrel and crew. Launching it and recruiting crew left the drill active until Transmit Order assigned mining duty. |

## Acceptance fixes

The follow-up probe covered every catalog objective and fixed the remaining stale drills:

- Combat drills now spawn their own Cinder rig; the seeded Cinder fleet no longer includes a rig.
- Brake zone uses a stopping distance inside its marked range. Precision trace requires an assayed ton, Core split requires an actual split, Shield discipline requires a shield burst, and Heat discipline fails if the pilot vents.
- Cargo recovery spawns moving cargo and waits for a real velocity match. Orbit hold requires ten consecutive seconds in range of the moving rock. Two seconds of idle time followed by nine seconds of holding did not finish the drill.
- Only Atlas plot allows Atlas during practice. The probe opens it with View, focuses an enabled three-hop chart marker, and sends controller input to select, plot and jump. It positions the ship at each gate. The drill stays active through the second jump and records the result after the third. Replotting resets the count.
- Relay supply counts cells stored in the Home depot instead of crew-delivery tonnage.
- Bulk cut follows the rock pushed by the cutter; the opening controller probe checks the current survey prompt and the Review Wake Award focus before spending a reward.
- Starting a drill clears the previous helm lock, course and radial state.

## Remaining checks

- The probe does not test first-launch file detection or a physical controller. Profile round-trip is covered with a temporary file, not a process restart.
- No blind campaign, independent human acceptance or medal calibration was performed in this pass; thresholds remain designer-set initial values.
