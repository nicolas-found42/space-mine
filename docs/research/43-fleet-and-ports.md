# Fleet and station art

The flight camera needs to distinguish a cargo carrier from a gunship during a turn. The shipyard needs to show how the same vessel changes after a refit. The atlas needs to communicate ownership even when a model is too small to read.

## Reference review

The study covered flight, equipment, station and fleet views. The following are design observations and choices for Far Claim.

- [Space Pirates and Zombies](https://minmax-games.com/SpacePiratesAndZombies/SPAZ_1/) led to an outline check before detailing each role. A read-only study of 15 local station and base images and 24 ships showed how narrow bridges can hold together large armored masses. The supplied octagonal reference led to four freight halls, a low transfer lock and shadowed joints. All production geometry is original.
- [Stellaris](https://store.steampowered.com/app/281990/) informed the separation between ownership marks on a chart and the model visible up close. [Endless Space](https://store.steampowered.com/app/208140/) informed the large isolated inspection area next to a compact list of choices. The yard keeps inspection and ordering separate. At tactical scale, the existing contact glyphs remain available.
- [Awesome open source games](https://github.com/smshahbaj/awesome-open-source-games) led to [Endless Sky's engine transforms](https://github.com/endless-sky/endless-sky/blob/5ce50d2f8aa9b900c47de947e6695195b267fa48/source/Ship.cpp#L181-L218) and [FreeOrion fleet icon sizes](https://github.com/freeorion/freeorion/blob/91ef3535f9d7c466656767a9b36466ff1f980c4b/UI/FleetButton.cpp#L199-L214). The exhaust position belongs to the engine section. The inspection view, tactical hull and distant symbol serve different scales.
- [Awesome gamedev](https://github.com/Calinou/awesome-gamedev) led to [SpaceshipGenerator](https://github.com/a1studmuffin/SpaceshipGenerator/blob/0fe0149c9d033ac53829c3ace8dddef97209f53c/spaceship_generator.py#L528-L536). [GameDev Toolkit](https://github.com/GameDev-Toolkit/awesome-GameDev-tool) led to [WaveFunctionCollapse](https://github.com/mxgmn/WaveFunctionCollapse). Far Claim fixes the role outline, seeds small details and checks section joins. [Awesome MonoGame](https://github.com/aloisdeniel/awesome-monogame) led to [Penumbra](https://github.com/discosultan/penumbra). The game bakes material relief and keeps a separate silhouette for sector lighting.
- The [spaceship generation study](https://arxiv.org/abs/2205.05834) treats feasibility as a constraint. The [map symbol study](https://arxiv.org/abs/2602.20022) examines separable visual variables. These are different tasks from playing Far Claim. They motivated checking physical connections and pairing color with shape. Neither establishes player recognition rates here.

## Reading the flight scene

Eight follow-up studies covered ship construction, station families, weapons, recovery, faction identity, the sky, cockpit instruments and fitting screens. The local SPAZ files supplied visual references. No gameplay timing or balance values were inferred from file names. These are the details we checked against the installation and how we applied them.

| Observation | Far Claim implementation |
| --- | --- |
| Separate cursor overlays for low power and full cargo | Put the current blocker and recovery action at the seam. Show heat and the number of aligned cutters there. |
| Five sizes of the first asteroid pickup, from 16 to 64 pixels | Keep the fractured piece’s physical outline and let the weight of the cargo change its bright facet and halo. |
| Distinct bullet and glow sprites, plus a beam core | Layer a narrow tracer over the wake. Keep both effects tied to a single shot. Keep the progress gauge clear of the incoming beams. |
| Separate shield art, civilian lights and bounty lights | Derive a shield edge from the assembled hull. Use house colors on the hull and a distinct emission color on the tool. |
| Nineteen background images including several blue and green skies | Use a seeded procedural gas sheet, cold and warm filaments, dust gaps, a different angle per sector and parallax stars. |

Compare the extraction scene [before](media/mine-before.png) and [after](media/mine-after.png). The [dredger](media/mine-bank.png) has three heads aligned at 78% heat. The [capital battery](media/fleet-volley.png) fires four bolts. The [frigate refit](media/fleet-hardpoints.png) brackets each linked position and previews the proposed damage type before purchase.

## Rebuild and extend

Run from the repository root with Blender 5.2. The game loads the checked-in PNGs and needs no local art tools.

```sh
blender -b -t 8 --python-exit-code 1 -P scripts/render_fleet.py
blender -b -t 8 --python-exit-code 1 -P scripts/render_fleet.py -- Ports
blender -b -t 8 --python-exit-code 1 -P scripts/render_fleet.py -- Hardware
dotnet run --project src/FarClaim.Desktop -c Release -- --capture /tmp/fleet-review
```

The first command rebuilds everything. The second rebuilds only stations and their attachable facilities. The third rebuilds the six guns and three standard cutters. Their 192-pixel cells share a recoil pivot. The articulated specialty tools use the same sockets. The orthographic camera covers three cells in each direction, 100 modeling units per cell. Ships point along positive X. Local port is the upper half of the sprite. The ship sheets use 384 pixels per cell. The model loader combines straight RGBA sections, applies the registry enamel, then creates a premultiplied texture and mip chain.

The visual recipe is separate from the installed fitting. A future editor can use the existing draft preview between frames.

```csharp
var draft = ShipAssembly.Stock(Hull.Frigate) with
{
    Port = Hull.Surveyor, Starboard = Hull.Miner,
    Engines = Hull.Hauler, Bridge = Hull.Capital
};
var texture = art.Preview(Banner.Freehold, draft);
```

The preview texture is borrowed until the next different draft or palette change. Store stable donor names and resolve them through the ship part manifest. The keel owns the tool and gun roots. The engine donor owns exhaust placement. Use the hull's mount budget and the existing design validator for fittings. The new visual donor recipe has no player-facing editing or persistence yet. The current panel editor still owns custom-frame gameplay.

The capture probe checks 1,296 individual section-to-keel connections across the four builders. It also checks distinct alpha silhouettes, exercises the specialist order and fits three separate utility kits. The connection test does not cover every multi-part combination, collision or firing arc. Compare the [baseline](media/fleet-before.png), [fleet](media/fleet-after.png), [assembled draft](media/fleet-draft.png), [equipment](media/fleet-equipment.png), [architecture](media/port-architecture.png) and [generated houses](media/port-houses.png).

For the flight comparison see Wake Exchange [before](media/wake-before.png) and [after](media/wake-after.png), plus the [frontier approach](media/port-frontier.png). The [specialist yard](media/fleet-yard.png) shows the stock Osprey. The [rig workshop](media/fleet-dorsal.png) shows the dorsal kit alongside both side mounts.
