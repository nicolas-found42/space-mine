# Physical asteroid fracture

## What ships in Far Claim

Each asteroid starts with an [irregular outline](28-asteroid-papers.md) on a 25 × 25 material grid. The game keeps it in the rock's own frame of reference. A hit deposits work at a particular exposed cell, and a nearby hit can deepen the same scar. Up to 16 separate scars persist per rock. The cutter's focus, temperature, distance and the material's hardness determine how quickly a cut finishes. At that point the tool removes a connected patch. Cut direction, tool width and a repeatable grain pattern determine which cells come away.

A flood fill follows shared edges through the surviving material. A diagonal touch alone cannot hold two pieces together. The largest remnant keeps its identity, orders and trace allocation. Other pieces with a whole-ton payload can be scanned, pursued and mined independently. They inherit the velocity of their starting point on the spinning parent. Ejection and recoil change their motion. The cut chip enters the cargo simulation, where a tractor can pull it back through a clear opening. A mixed cut records its trace portion separately. The simulation accounts for losses from stripping and overheating as residue.

The desktop renderer samples the original stone texture in the same coordinates on every fragment. Only a change in shape needs a new texture. Beams, shots, ship contacts, tractor visibility and the cockpit use the material grid. Sparks and dust are cosmetic. Remote crews take broad surface cuts and transfer the ore directly into their holds.

### Flying a cut

- Scan with **Q**. Aim at a face and hold **R**. Pause, move around the rock and return to the scar to continue it. If your sight line passes through a hole, turn towards a surviving edge.
- Use the Needle cutter for a local bite, the Split cutter for a wider peel or the Bore resonator for a narrow passage. **Z** recovers trace from a surveyed vein. **T** strips a wider patch from a surveyed rock at the cost of waste and heat.
- Hold **X** and **Space** on a surveyed rock to steady the pulse. After the anchor sets, release and move to a different face of the same rock. A second site over four cells away directs the cut towards the first anchor. Staying at the same spot usually pries off a cap. On a large outcrop a Bore resonator can open a second crack along a thin section. Watch the illuminated path and wait for the pieces to move clear before flying through.
- Ships can intercept a cutter and absorb heat and momentum. An unfocused beam can push loose cargo outside an active intake. Shots can strike cover or shove cargo. A fast hull impact can dislodge ore and damage the ship.

### Boundaries

The engine advances local bodies at 60 Hz. It approximates rock contacts with exposed cells, limits spin and uses a conservative forecast that ignores future rotation. Cut resolution is one cell. Payloads have whole-ton precision. Tiny islands can disappear as dust while the recoverable tons remain with larger pieces. A sector supports 38 rocks, including space reserved for pending lifts. Overflow becomes salvage. At 190 cargo pieces the game combines matching cargo and retains its quantity and average momentum. Combined and partially collected loads use a simpler cargo shape. The artificial high-density feed on the fitting test stand can renew its surface.

Save version 10 records occupied cells, motion, scars, anchor location and the equipment that fired an in-flight shot. An older save retains explicit rock bodies. Rocks without recorded geometry receive the new seeded outlines. Older saves cannot reconstruct the location of previous cuts. Record new replay proofs for this build.

### Verification

Run the [scenario suite](../../tests/FarClaim.Scenarios/FractureScenarios.cs) with `dotnet run --project tests/FarClaim.Scenarios -c Release` from the repository root. It compares opposite impacts with an untouched control, strikes the inside of a hollow remnant, checks every cell across a split, resumes mid-cut, tests cargo and traffic interception, and fires 148 shots into a 38-rock belt while reloading a parallel run. See the [README](../../README.md#run-checks) for desktop campaign replays.

The following references informed the design. Far Claim uses its own C# simulation and MonoGame renderer.

## Primary evidence

- Box2D supports attaching multiple non-self-colliding shapes to one body, and the shapes can contribute to its mass properties. The simulation manual explicitly describes removing a shape as a breakable-object technique. Its collision manual describes solid convex polygon shapes with up to eight vertices, so concave outlines need a compound representation with this API. [Box2D simulation manual](https://box2d.org/documentation/md_simulation.html), [Box2D collision manual](https://box2d.org/documentation/md_collision.html)
- NVIDIA Blast models connected prefractured chunks as actors. Damage weakens bonds and an island search identifies the connected groups that become separate actors. This offers a reference for data layout and change propagation in Far Claim's own 2D implementation. [NVIDIA Blast support model](https://docs.omniverse.nvidia.com/kit/docs/blast-sdk/latest/docs/api/introduction.html)
- Godot's polygon difference API documents that an interior subtraction can return both an outer boundary and a hole. An exact arbitrary cut representation needs to preserve that distinction across rendering, collision and material allocation. [Godot Geometry2D](https://docs.godotengine.org/en/4.3/classes/class_geometry2d.html)
- Kodera's published description positions ΔV: Rings of Saturn as top-down asteroid excavation with physical flight. Its developer diary describes estimating mineral composition in the cargo hold. A later update describes coordinating ship systems that can compete for the same ore chunk. Together these suggest making fragments identifiable physical targets for survey and collection. [Kodera game page](https://koder.itch.io/dv-rings-of-saturn), [Mineral scanner diary](https://games.kodera.pl/games/delta-v/microseismic-laser-mineral-scanner/), [Ring Commander release notes](https://games.kodera.pl/games/1-62-6-ring-commander/)
- Noita developer Petri Purho describes using marching squares to outline a rigid body's material pixels, simplifying the outline, triangulating it for Box2D and recalculating body geometry after losing a pixel. This makes a raster mask plus rebuilt collision a credible alternative if brush-shaped excavation becomes central. [Noita GDC talk, rigid body section](https://www.youtube.com/watch?v=prXuyMCgbTc&t=342s)
- Erin Catto's Solver2D article expresses the rotational contribution of a contact impulse using the moment arm and inverse inertia. An off-centre collision should spin a small fragment differently from a collision through its centre, even when the incoming impulse is identical. [Box2D Solver2D article](https://box2d.org/posts/2024/02/solver2d/)

## Geometry alternatives considered

| Approach | What it buys | Main cost |
| --- | --- | --- |
| Convex cells with breakable bonds | Repeatable seams, simple connectivity, stable ore IDs and valid compound shapes from generation | Cell size and partition bias limit precision. Curved outlines need sufficiently fine cells or bounded clipping of touched cells. |
| Polygon boolean cuts | Tool path can produce continuous details and holes at the chosen geometric resolution | Multi-loop output, disconnected islands, degenerate slivers, triangulation or convex decomposition and per-material clipping must all agree. |
| Raster mask with a rebuilt outline | Simple brush subtraction, fine irregular shapes and a direct local representation of material | Grid resolution sets accuracy. Outlining, simplification and decomposing every affected region add cost and can change clearance. |

We chose a raster mask with direct cell queries. The renderer can interpolate the visible edge without triangulating the collision geometry. Rebuilding a continuous contour remains an option if grid edges become distracting at larger zoom levels. The existing [mining operations](23-mining-operations.md) provide the context for surveys, crews and recovery.

## Source manifest

| Source | Owning authority | Scope |
| --- | --- | --- |
| [Simulation](https://box2d.org/documentation/md_simulation.html) and [Collision](https://box2d.org/documentation/md_collision.html) | Box2D project | Compound body shape attachment, polygon constraints and breakable shape removal |
| [Support model introduction](https://docs.omniverse.nvidia.com/kit/docs/blast-sdk/latest/docs/api/introduction.html) | NVIDIA | Bond damage and connected actors |
| [Geometry2D](https://docs.godotengine.org/en/4.3/classes/class_geometry2d.html) | Godot project | Polygon subtraction and hole semantics |
| [Game page](https://koder.itch.io/dv-rings-of-saturn), [minerals diary](https://games.kodera.pl/games/delta-v/microseismic-laser-mineral-scanner/) and [release notes](https://games.kodera.pl/games/1-62-6-ring-commander/) | Kodera | Excavation gameplay, observing ore composition and sharing physical ore targets |
| [Exploring the Tech and Design of Noita](https://www.youtube.com/watch?v=prXuyMCgbTc&t=342s) | Noita developer Petri Purho, speaking at GDC | Outlining and remeshing destructible 2D rigid bodies |
| [Solver2D](https://box2d.org/posts/2024/02/solver2d/) | Erin Catto, Box2D author | Contact impulses, mass properties and rotation |

**Audit 2026-12-16 (HEAD 3e03059).** Corrected the save version from 9 to 10 (`src/FarClaim.Core/SaveGame.cs:64`; rock-body, scar, anchor and shot-emitter validation at `SaveGame.cs:415-423,536`). Confirmed against source and scout 31: 25×25 grid, 16-scar cap and 4-connected fill (`RockBody.cs:8-26,209-226,378-382`), 38-rock cap including lift pieces (`Campaign.cs:32`; `MoonMining.cs:41-42`), 190-piece debris merge (`Flight.cs:349-404`), and the 148-shot, 38-rock stress case (`tests/FarClaim.Scenarios/FractureScenarios.cs:392-413`). External design links were checked for resolution only; the cited source details were not re-verified this pass.
