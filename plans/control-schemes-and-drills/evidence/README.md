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

## Remaining checks

- The probe does not test first-launch file detection, a physical controller or a profile restart with saved medals.
- Several objectives are incomplete. Slalom checks all gates at once. Refit completes immediately. Shield discipline checks only the kill. Practice also blocks navigation to other decks, which limits station and fleet drills.
- No blind campaign, independent human acceptance or medal calibration was performed in this cleanup.
