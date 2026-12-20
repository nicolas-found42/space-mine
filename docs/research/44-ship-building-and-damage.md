# Ship building, contact mining and section damage

This study set out to make five changes:

- Let players swap whole hull sections.
- Make mounted hardware look cast into the hull rather than bolted on.
- Let a cutter bore through rock where it touches.
- Let hulls collide.
- Have hits tear sections off a ship instead of exploding it at zero hull.

Three agents read awesome lists for open-source projects. Three more searched arXiv. Further agents studied selected engines at pinned revisions. Material source claims were checked against the cloned code and with Jev. Prose fetched from the web that Jev screened as unsafe was discarded.

## Reference review

These are design observations. Far Claim copies no code or assets from these projects.

- **Section split and momentum.** [Space Engineers](https://github.com/KeenSoftwareHouse/SpaceEngineers/blob/54f2f0f3169cda687a25a438097902a43bdfa603/Sources/Sandbox.Game/Game/Entities/Cube/MyCubeGrid.cs#L944-L955) gives a split grid the parent's angular velocity and the parent's velocity at the new centre of mass, with no extra explosion impulse. Far Claim's torn sections start the same way (v + ω × r) and add only a gentle push away from the keel.
- **Localized wear without a generic death.** [StarRuler 2](https://github.com/BlindMindStudios/StarRuler2-Source/blob/beec9bff697ffbebafaeb66d0cba1856a02cb6db/source/game/obj/blueprint.cpp#L1159-L1208) wears individual hexes and scales each subsystem by its working share. Its ship death still [plays an explosion and adds debris](https://github.com/BlindMindStudios/StarRuler2-Source/blob/beec9bff697ffbebafaeb66d0cba1856a02cb6db/scripts/server/objects/Ship.as#L667-L699). Far Claim keeps the wear-to-function link, uses five sections instead of hexes, and replaces the death path with drift-apart pieces. StarRuler's hit selection and fractional rounding use random numbers, so Far Claim chooses the section deterministically from the ship-local impact point.
- **Capsule contact.** [Box2D.NET](https://github.com/ikpil/Box2D.NET/blob/154bacd0fddc0e72e484d3061cdc76aa2d842994/src/Box2D.NET/B2Manifolds.cs#L262) and [Aether.Physics2D](https://github.com/tainicom/Aether.Physics2D) separate capsule manifolds from a sequential impulse with a restitution threshold. `HullContact.cs` uses one capsule per keel, a velocity-only spring below that threshold and a mass-weighted bounce at the contact point above it. The impulse also turns both hulls.
- **Contact-local carving.** [Breaking Good](https://arxiv.org/abs/2111.05249) projects an impact onto precomputed fracture modes and splits only into connected components. The fracture-carving survey recommended keeping Far Claim's existing cell grid as the authority for mass and splits. A cut should remove only material the tool actually reaches, and a body should split only when no connected path remains. `Fracture.Bore` now follows that rule.
- **Valid assemblies.** The [Space Engineers spaceship generator study](https://arxiv.org/abs/2205.05834) treats connectivity and required parts as hard constraints, and style fit to hand-made ships as a soft score. The section builder enforces two hard rules: a donor within one size class and matched flanks. Style fit comes from casting every section in the same procedural pipeline and enamel. [SpaceshipGenerator](https://github.com/a1studmuffin/SpaceshipGenerator/blob/0fe0149c9d033ac53829c3ace8dddef97209f53c/spaceship_generator.py) and the [awesome-gamedev](https://github.com/Calinou/awesome-gamedev) list supported baking hardware seats into the hull geometry rather than layering separate sprites.

## What changed

| Request | Implementation |
| --- | --- |
| Ship building | Parts → Frame Materials → Hull Sections swaps the keel, either flank, the engines or the bridge for a donor within one size class. The yard prices the difference, and the keel donor brings its gun and cutter count. See [Workshop](../implementation/workshop.md). |
| Integral hardware | The procedural Blender keels gain cast barbettes and prow cowlings at per-hull slots. Stock hulls no longer draw turntables, struts or cowling plates. Guns, cutters and utility kits take the hull's enamel. |
| Contact mining | The beam heats the exact face cell it reaches and bores a channel along the ray. A rock splits only when that channel severs it. See [Mining](../implementation/mining.md#contact-point-boring). |
| Collisions | Hulls are oriented capsules with angular impulse. Above 70 u/s closing speed, both ships take ram damage on the section struck. |
| Section damage | Damage type, impact speed, angle and location decide which section wears and when it tears away. A ship whose keel or hull fails drifts apart in pieces. See [Presentation](../implementation/presentation.md#section-damage-collisions-and-breakup). |

Compare the [hull sections page](media/ship-sections.png) and the [fitted fleet](media/ship-integral-hardware.png) with the earlier [equipment sheet](media/fleet-equipment.png).

## Limits

- The impulse uses discrete contact at 60 Hz. Very fast hulls could pass through each other in one tick. The surveyed swept time-of-impact methods were deferred.
- Projectile penetration is a scalar bite per damage type. There is no ballistic-limit or ricochet curve.
- Weapon impacts still blast a crater around the hit cell. Precomputed fracture modes were left for later.
- Panel-grid custom layouts keep bolted mounts, because their sockets move with the grid.
