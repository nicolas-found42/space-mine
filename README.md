# Far Claim

Start with one mining ship at Needle’s Wake. Cut ore out of a moving asteroid, bring the loose cargo back to port and use the proceeds to put a second ship to work. As your fleet grows, the challenge shifts from flying a profitable sortie to keeping seven connected claims supplied and defended.

**[Flight manual](https://nicolas-found42.github.io/space-mine/)** · [First sale](docs/index.md#make-your-first-sale) · [Controls](docs/controls.md)

![The Wren rig beside Wake Exchange after a survey, with the next cut marked in the cockpit](docs/media/wake.png)

## Launch

Far Claim is a 2D desktop game built with C# and MonoGame DesktopGL. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run this command from the repository root on a machine with OpenGL.

```sh
dotnet run --project src/FarClaim.Desktop -c Release
```

Choose **Launch Expedition** on an empty slot. If the game resumes an existing campaign, you can [start in a separate slot](docs/saves.md) or [play the demo](docs/index.md#try-the-demo).

## First sortie

Start with **Bulk**. Survey, aim at a rock and move closer until its brackets thicken. Hold the cutter, then fly slowly through the loose pieces. Bring **12 t** to Wake Exchange, brake inside the ring and dock. Confirm **Sell Hold** to get paid.

| Default | Survey | Aim | Forward | Brake | Cut | Dock | Confirm |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Classic keyboard | Q | A / D | W | Space | R | E | Enter |
| Standard controller | X | Right stick | Left stick up | LB | LT | A | A |

- [Learn how cargo, credit and claims fit together](docs/learn.md).
- [Give a crew its first mining order](docs/crew.md).
- [Install a data mod](docs/implementation/data-mods.md) or [design a ship](docs/implementation/workshop.md).

## Run checks

```sh
dotnet build -c Release
dotnet run --project tests/FarClaim.Scenarios -c Release
```

The scenario runner uses a bounded parallel worker pool by default, serializes two exclusive scenarios, reports the slowest cases and can write a versioned timing report for rerunning failures. See [checks and reports](docs/checks.md) and the [runner options](docs/reference.md#scenario-runner). The scenario runner works without graphics. See [record and replay a sortie](docs/checks.md) for a rendered check, or follow the [moderator procedure](docs/playtesting.md) for an unaided campaign.

## Explore the project

| Path | What lives here |
| --- | --- |
| [Core](src/FarClaim.Core/) | Flight, trading, fleet orders, campaign progression and saves |
| [Desktop](src/FarClaim.Desktop/) | Rendering, audio, input and the desktop client |
| [Scenarios](tests/FarClaim.Scenarios/) | Simulation checks and recorded campaign routes |
| [Documentation](docs/index.md) | [Build and publish the manual](docs/publishing.md), [implementation notes](docs/implementation/) and [historical research](docs/research/) |

The bundled font atlases use [Barlow Condensed](src/FarClaim.Desktop/Assets/barlowcondensed-OFL.txt) and [IBM Plex Mono](src/FarClaim.Desktop/Assets/ibmplexmono-OFL.txt) under the SIL Open Font License.
