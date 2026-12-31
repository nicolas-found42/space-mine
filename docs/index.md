# Fly your first sortie

Take your ship from your home belt to its first sale at Wake Exchange. You’ll need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and an OpenGL display.

## Launch the game

From the root of the [Far Claim checkout](https://github.com/nicolas-found42/space-mine), run the desktop client.

```sh
dotnet run --project src/FarClaim.Desktop -c Release
```

Choose **Controller** (recommended), **Classic Keyboard** or **Keyboard + Mouse**. Select **Start Guided Campaign** to earn your first sale in your own ship. **Skip Tutorial** opens the chart, where **Launch Expedition** starts with your chosen settings. If you arrive in an existing campaign, [open a fresh save slot](saves.md).

[![The ship below Wake Exchange after surveying the belt. The lower right panel shows 12 tons still to load.](media/wake.png)](media/wake.png)

## Make your first sale

On DualSense use **Square** to survey, **L1** to brake, **L2** to cut and **Cross** to dock or confirm. The steps below also show Classic keyboard and Xbox controls. Keep **Bulk** selected. Trace and Pulse are optional.

1. Press **Q** or **X** on the controller to [survey](learn.md#survey-and-recovery). Follow the marked seam.
2. On a controller, tilt the **left stick** slightly to point the cutter, then push farther to fly. On a keyboard, turn with **A/D** and tap **W** to thrust along the nose. Brake with **Space** or **LB** before you hit the rock.
3. When the brackets thicken, hold **R** or **LT**. Aim at solid rock again if the beam passes through a gap. Fly slowly past the pieces to collect them.
4. Once you have **12 t**, follow the gold arrow back to Wake Exchange. Release thrust to coast. Hold **Space** or **LB** to slow to **105 u/s or less**. When **Dock now** appears inside the ring, press **E** or **A**.
5. Check that **Sell Hold** is selected in the Exchange, then press **Enter** or **A**. After the first 12 t sale, select **Charters** to review **Cash at the Wake**.

The blue rock holds [fuel ice](learn.md#fuel-ice). Hold the same cutter inside its vapor ring and aim clear of solid targets to skim. Keep the ice for sale or open Mining to review fuel options.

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
