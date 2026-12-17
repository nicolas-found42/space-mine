# Flight presentation and audio

| Research | Implemented path | Verification entry point |
| --- | --- | --- |
| [05](../research/05-ui-audio.md), [15](../research/15-game-feel-and-feedback.md), [32](../research/32-scout-design.md), [38](../research/38-comparison.md) | `FlightPresentation.cs` supplies live combat, industrial berth, deep cut, and ambient conditions to `FlightAudio.cs`. Berthing selects the filtered loop and preserves a quiet port bed. Independent ambience mixer, stronger cue ducking, 120 ms drive release constant, and separate scrape, shield, shield-break, hull and full-hold sounds. The cockpit uses the struck ship and outcome to accent the relevant gauge. | `ALSOFT_DRIVERS=null dotnet run --project src/FarClaim.Desktop -c Release -- --audio-probe` exercises live mix routing, voice selection, and PCM budget. The null backend cannot judge speaker output or loop clicks. |
| [03](../research/03-visuals.md), [12](../research/12-space-art-direction.md), [15](../research/15-game-feel-and-feedback.md), [18](../research/18-desktop-ui-references.md), [25](../research/25-interface-benchmark.md), [32](../research/32-scout-design.md) | `FlightView.cs` reveals the destination sky before drawing the flight field, and dims star and planet halos at tactical zoom. `Procedural.cs` creates five original landmark compositions with a recurring ash crescent on the Wake–Orchard lane. `FlightEffects.cs` uses a tangential contact mark, shield arc or angular hull mark and trims bloom under Low Flash. Captions use committed signals, distinguish berth and departure, and work with muted sound. | `PresentationScenarios.Run()` checks the rejected and committed berth and gate signal edges. Compare `--capture` profiles with `FAR_CLAIM_CAPTURE_COLORBLIND=1` (2 and 3 select the remaining palettes), `FAR_CLAIM_CAPTURE_LOW_FLASH=1`, and `FAR_CLAIM_CAPTURE_CAPTIONS=1`. |
| [13](../research/13-faction-identity.md), [26](../research/26-asset-workbench.md), [32](../research/32-scout-design.md) | `ProceduralPalette.cs` extends accessibility palettes to faction, material and biome tints as well as lazily regenerated world art. Installed facilities carry banner-specific joints from their persisted construction frame. The desktop project embeds the two runtime font PNGs and retains the off-line illustration sources and outputs in the repository. | Compare the faction and cockpit captures at matched resolution. The project resource allowlist can be checked directly in `FarClaim.Desktop.csproj`. |
| [03](../research/03-visuals.md), [12](../research/12-space-art-direction.md) | `VisibleBenchmark.cs` samples DesktopGL draw calls and texture binds before presentation resets the metrics, logs main-thread allocations, and counts over-budget submissions. Hidden benchmark mode disables VSync and labels its output independently. | Default `--benchmark` requests VSync. Set `FAR_CLAIM_BENCHMARK_HIDDEN=1` for a background workload. The measured submission intervals do not represent physical display cadence. |

Source review confirmed the live environment and sky draw ordering with Jev. See the [integrated verification](verification.md) for the final desktop and sound checks. Remaining evidence includes physical 30/60/120 Hz and speaker-loopback timing, photosensitivity exposure through full-speed playback, foreground contrast and team recognition testing in grayscale, and pre/post workload comparisons on a named reference machine. The macOS VoiceOver announcement bridge has separate [accessibility checks](controls.md).


## Bloom and sector light

Set `FAR_CLAIM_BLOOM=post` for the optional half-resolution bloom. The game draws beam and player-impact emission into a separate target, runs a normalized separable five-tap blur, and clips additive composition to the flight field before drawing HUD text and controls. Normal flight feedback remains present with the default stock path, Low Flash, or reduced motion. The post path uses the installed SpriteBatch runtime. Two cardinal opacity rims carry a fixed sector light across rotating hulls and rock silhouettes. The hull masks come from its existing procedural opacity. Rock rims use the actual fracture topology, and distant rocks and compressed contacts skip the additional rims.

`FAR_CLAIM_BLOOM=shader` loads the checked-in DesktopGL effect. The binary was produced on Apple silicon with MonoGame MGFXC 3.8.6.1, the preinstalled Wine 11, and a temporary prefix containing .NET 9.0.15 Windows x64, the official `fxccs` helper, and the DirectX shader compiler. The compiler command was `mgfxc Bloom.fx Bloom.mgfxo /Profile:OpenGL`. The prefix and tool were local to scratch space. No system packages were installed. A second compile produced byte-identical output. The source SHA-256 is `43a356703312d6dc664d7947271917ace5b6c8c0b0b106801c0d3be47bbc5408`, and the binary SHA-256 is `60868f02d4abab5859ab8fdaa0b0a27ef6db30b76b359c64ffd12d0a6c3b8dd4`. The SpriteBatch post effect and stock fallback remain available without runtime compiler tools. [MonoGame Effects Compiler](https://docs.monogame.net/articles/getting_started/tools/mgfxc.html) · [MonoGame Wine requirements](https://docs.monogame.net/articles/getting_started/tools/wine_setup.html)

The isolated Release build completed with zero warnings and errors. Running `FAR_CLAIM_BLOOM=post FAR_CLAIM_BLOOM_PROBE=1` with `--capture` exited zero. The 101×53 readback measured 35, 23, and 6 on the center, adjacent, and outer tap, with symmetric falloff, zero at the first out-of-kernel sample, and the opaque HUD sample preserved. The same run verified that opposing directions light opposing silhouette edges. The hidden run with `FAR_CLAIM_BLOOM=shader` loaded the embedded OpenGL effect and exited zero with taps 36, 24 and 6. A separate build without bytecode exited zero and reported stock fallback. Broader hidden 1280×560 captures produced tactical and helm frames. A first run stopped at a Charter Office treasury assertion. A later run passed that check and stopped at the master mixer focus assertion. No physical screen or loopback was measured.


## Sprite batching

`DrawingAtlas.cs` packs both embedded fonts and the stationary drawing masks into one texture. Extruded edges retain clamped bilinear sampling. `Draw2D.cs` keeps the existing SpriteBatch draw order, metrics, sizes, tints, and blend states. `FragmentAtlas.cs` packs immutable asteroid pieces into reusable 1024-square texture pages, releasing cells outside the current view and disposing every page with the palette cache or game.

Two 1280×560 captures used the same source snapshot with only the rendering changes varied. Both reached the same existing disabled Station control in the battery fixture. Before that, each verified 24 distinct hull silhouettes, the 250-contact layout, and committed helm transitions. The faction plate differed by at most one code value on any color channel. Larger differences in controls and small asteroids reflect visible gradients and geometry restored by bypassing empty mip levels. Direct GPU readback found that the old narrow gradients and radial glow contained the authored level-zero alpha but zero alpha in levels 1–6. The packed textures preserve those masks at minified sizes. The current Release build completed with zero warnings or errors.

Measured back to back on an arm64 Apple M5 Pro running macOS 27.0.1. Both same-source 60-second DesktopGL benchmarks ran hidden at 1440×900 with VSync disabled. Both exited zero after 3,600 ticks, delivered 617 t, and produced digest `9F813ADD641C8AC1EF835CEEE1F07D653D828E18D50FF020FDD769B54BBF40AB`.

| Metric | Separate textures | Shared atlases |
| --- | ---: | ---: |
| Draw calls p50 / p95 / p99 | 389 / 535 / 576 | 35 / 42 / 62 |
| Draw CPU p50 / p95 / p99 | 0.58 / 0.74 / 0.89 ms | 0.19 / 0.31 / 0.38 ms |
| Main-thread allocation p50 / p95 | 3,696 / 4,928 bytes | 3,056 / 3,392 bytes |
| Frames above 32 draw calls | 53,450 / 53,450 | 60,980 / 92,878 |
| Draw-start intervals above 16.67 ms | 5 / 53,449 | 1 / 92,877 |

A sample of the active Atlas tab's dark lettering against the amber fill measured 12.09:1 before and 12.49:1 after from median dark and light pixels in the same 38×16 crop. This is a local contrast reading. The physical display cadence and the full interface contrast audit remain open.


## Art workbench automation

Run `python3 scripts/art_workbench.py --preview --output /tmp/far-claim-art-preview` for a batch render and output manifest. Omit `--preview` for full resolution. Add `--verify` to validate the existing PNGs and compare them against the saved manifest without launching Blender. The workbench reports dimensions, decoded scanline integrity and SHA-256, and the render manifest records the Blender version and both source digests. The output directory is explicit.

The full-size files in `src/FarClaim.Desktop/Assets` passed the verifier and agreed with the four published digests in [research note 26](../research/26-asset-workbench.md). The preview command exercised all four original scene scripts with Blender 5.2.2 LTS and produced 512×512 Exchange, 960×495 Hangar, and 960×480 Mining and Wake plates in scratch space. The four checked-in legacy PNGs were preserved.

`python3 scripts/art_workbench.py --reference-manifest "ui-workand/Combined Sources.csv"` checks the optional local reference library using Pillow. The check decoded all 1,558 rows, matched the recorded dimensions and hashes, and found no duplicate paths or image digests. The reference library remains outside the game build.

## World pass batching

`FlightView.cs` selects the first fragment texture page for world-only lines and glow masks. `FragmentAtlas.cs` stores byte-identical copies of those masks next to rotating fragments. This removes the texture changes between a flotsam piece and its glow while preserving the sequence of sprites and annotations. The HUD retains its own texture source. At a traced heavy frame the world pass accounted for 43–44 of 53–54 calls before this change.

A same-source 1280×560 comparison matched 33 captures pixel for pixel. Both early broad capture runs stopped at the same battery-policy assertion. The integrated captures now complete the battery check and continue through controller and Fleet probes. The compiled effect, SpriteBatch post effect, and stock path stay selectable with the same environment setting.

The matched 60-second hidden DesktopGL benchmarks at 1440×900 both exited zero and completed 3,600 ticks, delivered 617 tonnes, and returned digest `BB86DA2E6692BFA41AA59F11A3D897B8209B41A1A95701552326CF2D6262916F`. With the same later simulation snapshot on both sides, draw-call p50/p95/p99 changed from 20/30/49 to 18/20/21. The maximum dropped from 58 to 21, so zero of 75,257 final frames exceeded the 32-call target. Render CPU p95 changed from 0.45 ms to 0.36 ms. The baseline logged 241,200 requested decorative particles and the candidate logged 239,190, a difference of one scheduled benchmark burst. Both peaked at 2,200 active and 46 drawn. This measures application renderer calls and timings on the same host described above.

## Research implementation briefs

- The Atlas `OUTPUT` layer (key `4`, mapped in [AtlasView.cs](../../src/FarClaim.Desktop/AtlasView.cs)) renders the commodity production overlay, its downstream dependencies and recent station history buckets. The Routes layer maps lane width to trailing fulfilled tonnage and labels the legend in tons per 60 seconds. Traffic rows and interrupted-lane markers are clickable hotspots that select the responsible hull and show its blocking status.
- Fleet order detail now prefixes the order lifecycle stage (awaiting stock, reserved, loading, in transit, unloading, blocked or delivered) before the standing-order status ([FleetView.cs](../../src/FarClaim.Desktop/FleetView.cs)).
- Cursor-anchored flight zoom keeps the world point under the pointer fixed while zooming and eases back to the hull; reduced motion snaps directly ([FarClaimGame.cs](../../src/FarClaim.Desktop/FarClaimGame.cs)).
- Settings adds a Photosensitivity filter that forces low flash, captions and reduced motion ([SettingsView.cs](../../src/FarClaim.Desktop/SettingsView.cs)).
