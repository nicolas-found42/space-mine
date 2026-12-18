# Control schemes and drills verification

The [plan](../plan.md) describes the intended release. These checks cover the automated paths below. Human playtesting and medal calibration remain open.

## Reproduce the checks

Run from the repository root with .NET 10 and OpenGL.

```sh
run=$(mktemp -d)
dotnet build -c Release
dotnet run --no-build -c Release --project tests/FarClaim.Scenarios
dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/desktop"
FAR_CLAIM_HELM_CAPTURE=1 dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/helm"
FAR_CLAIM_CAPTURE_SIZE=1280x720 FAR_CLAIM_EXPEDITION_CAPTURE=1 dotnet run --no-build -c Release --project src/FarClaim.Desktop -- --capture "$run/expedition"
```

| Check | Observed result |
| --- | --- |
| Release build and core scenarios | Zero warnings or errors. All 166 scenarios passed. |
| Desktop | 24,223 labels passed the contrast check. The lowest measured ratio was 4.53 to 1. |
| Helm | The probe cycled the pad preset, saved and reloaded the button map, restored Classic from Custom, and checked PlayStation face and trigger labels. |
| Expedition | The probe selected Mining, Combat and Flight through the category buttons. Bulk cut earned gold in 2.7 seconds. The campaign digest and save generation count stayed unchanged. Combat and flight were exited early. |
| Picker and handbook | The probe opened the picker directly, selected Keyboard + mouse and opened Ship physics. A strafed with the cursor at rest. Moving the pointer engaged aim. |

The [original range](practice-main.png) on `1657dc9` and the [Mining tab](practice-mining.png) show the same expedition checkpoint at 1280 × 720. The original awarded 20 points for mining. The new range records the time to extract 20 tons.

## Drill review checks

A temporary desktop probe compared `40426ab` with the review fixes at 1280 × 720. It used a fresh practice campaign for each drill and verified that the original campaign digest was restored. These checks used simulated input and setup fixtures.

| Drill | Before | After |
| --- | --- | --- |
| Slalom | Visiting the five gates in order never finished the drill. | Placing the ship 38 units from gates 2, 1, 1, 3, 4, 5, 2, 3, 4, 5 finished only on the last visit. |
| Boarding | A disabled hostile rig 190 units away qualified for boarding, but the [cockpit lacked Board](boarding-before.png). | The [Board action appeared alongside the timer](boarding-final.png). Selecting it started a boarding party and completed the drill. |
| Sell loop | F4 stayed in the cockpit. | F4 opened Station. Sell Hold followed by undocking completed the drill. |
| Refit | One idle tick awarded gold. | The drill stayed active until installing a Spindle torch for 222 credits. |
| First crew order | Station was blocked and the miner cost more than the starting balance. | The practice budget covered a Kestrel and crew. Launching it and recruiting crew left the drill active until Transmit Order assigned mining duty. |

## Remaining checks

- The probe does not test first-launch file detection, a physical controller or a profile restart with saved medals.
- Shield discipline checks only the kill. The review checks did not cover every objective or correct any previously saved Refit times.
- No blind campaign, independent human acceptance or medal calibration was performed in this cleanup.
