# Fly your first sortie

Take your ship from Needle’s Wake to its first sale at Wake Exchange. You’ll need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and an OpenGL display.

## Launch the game

From the root of the [Far Claim checkout](https://github.com/nicolas-found42/space-mine), run the desktop client.

```sh
dotnet run --project src/FarClaim.Desktop -c Release
```

Choose **Launch Expedition** on the new campaign chart. Keep the default settings for this flight. If you arrive in an existing campaign, [open a fresh save slot](saves.md).

[![The ship below Wake Exchange after surveying the belt. The lower right panel shows 12 tons still to load.](media/wake.png)](media/wake.png)

## Make your first sale

1. Press **F10 → Wake Check-Out** to see your progress. Return to the cockpit with **Esc**.
2. Aim at the three nearby boulders and press **Q** to [survey](learn.md#survey-and-recovery). Use **W** to close the distance and **Space** to slow down.
3. Hold **R** on a surveyed face. Drift close to the loose pieces until the hold meter rises. If the cutter stops, aim at solid rock again. Try **Z** on a surveyed high-grade vein for the trace step.
4. Bring at least **12 t** back to Wake Exchange. Brake to **105 u/s or slower** inside the berth ring and press **E**.
5. Choose **Station → Exchange → Sell Hold**. Once you’ve sold 12 t in total, look for **Cash at the Wake** in **Charters**.

Next, [commission a miner and collect its first receipt](crew.md). For different bindings or a gamepad, see [Controls](controls.md).

## Try the demo

Run the [`--demo`](reference.md#--demo) mode in its own [slot](learn.md#save-slots).

```sh
dotnet run --project src/FarClaim.Desktop -c Release -- --demo
```

## Run the simulation

To check the [simulation](learn.md#simulation-and-replay) without opening a window, run the scenarios. Look for the passed count at the end.

```sh
dotnet run --project tests/FarClaim.Scenarios -c Release
```

You can also [record and replay the opening](checks.md).
