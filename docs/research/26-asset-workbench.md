# Artwork and screenshot references

## What ships

Four legacy PNGs remain embedded in the desktop game project (`Assets/*.png` is an `EmbeddedResource` in `FarClaim.Desktop.csproj`), but **at HEAD `3e03059` they are unreferenced dead payload**: `Procedural.cs` bakes all runtime art, and the `Exchange`, `Hangar`, `Mining` and `Wake` properties resolve to generated textures (home station, blueprint plates, nebula) rather than these files (`Procedural.cs:42-54`). The scene files are Python programs in this repository. They build the legacy art from geometry, lighting, gradients and seeded noise, reading no photographs, game screenshots, external textures, models or image generation services. The game needs none of the authoring tools at runtime.

| Legacy file in src/FarClaim.Desktop/Assets | Pixels | How it was made |
|---|---|---|
| Exchange.png | 1024 × 1024, RGBA | A twelve-spoke orbital station assembled from repeating mechanical parts. Its amber structures leave cyan for the navigational overlay. |
| Hangar.png | 1920 × 990, RGBA | A twin-rail Wren and dock machinery seen obliquely. The ship and bright work lights occupy the open side of the fleet panel. |
| Mining.png | 1920 × 960, RGBA | A work vessel and a cutting site on irregular rock meshes. Negative space leaves room for the charter summary. |
| Wake.png | 2304 × 1152, RGB | A warped gradient field with warm and cool filaments, dark pockets and a seeded distribution of stars. |

## Rebuild

Run these commands from the repository root with Blender on the path. The recorded build used Blender 5.2.2 LTS, CPU Cycles at 128 samples with denoising disabled, and Blender’s bundled NumPy for the sky. [Command line rendering](https://docs.blender.org/manual/en/latest/advanced/command_line/render.html) keeps the build independent of the interactive scene. See [Blender’s license notes](https://www.blender.org/about/license/) for the distinction between the software and original artwork.

```sh
for scene in Exchange Hangar Mining
do
  blender -b --factory-startup -t 12 --python-exit-code 1 -P scripts/render_shipyard.py -- "$scene" || exit 1
done
blender -b --factory-startup --python-exit-code 1 -P scripts/render_wake.py
shasum -a 256 src/FarClaim.Desktop/Assets/{Exchange,Hangar,Mining,Wake}.png
```

A full run replaces the four outputs. For a quick review, create `.afk/ui`, add `--preview` after the scene name and use `-- --preview` after the sky script path. Preview images go to that directory. Examine the output in context at the berth, fleet registry, charter office and on the atlas. A bright contour through a label is a reason to adjust the light or composition before changing the text.

[Scene construction](../../scripts/render_shipyard.py) and [sky synthesis](../../scripts/render_wake.py) produced these SHA-256 digests. They are the digests of the legacy PNGs still checked in; at HEAD `3e03059` those PNGs are not loaded, so rebuilding them changes only the dead embedded assets, not the procedural runtime art. A second sky render matched exactly on the same machine. Cycles builds and PNG metadata can vary across hosts.

```text
5c513ad065289426083a9009323c90024ba920c03097799f3a91022f4fdae5b7  Exchange.png
fcc28b579c0de74a6b0573d119241ff43963f0334bee3d2a79f98cc729e639c6  Hangar.png
b0545bc7e95a0baa109463354fce43644de86fedaf132d6aa904c4f645c23f4b  Mining.png
6f2f7308e68d215e0d4e85733ca25284abcd876ce25d9527b5439186f29fbef9  Wake.png
```

## Tool survey

Four parallel searches covered these workflows. The selection criteria were silhouette quality in a small viewport, control of the area behind text, ability to rebuild without a graphical session, provenance of inputs and the number of new runtime dependencies. The alternatives were researched. Only the selected rendering approach was used to produce the four files.

| Area | Candidates and evidence | Choice for this game |
|---|---|---|
| Ship and station geometry | [Blender geometry instances](https://docs.blender.org/manual/en/5.2/modeling/geometry_nodes/instances/instance_on_points.html), [Bool Tool](https://extensions.blender.org/add-ons/bool-tool/), [ND](https://extensions.blender.org/add-ons/nd/), [build123d](https://build123d.readthedocs.io/en/latest/import_export.html), [FreeCAD](https://www.freecad.org/downloads), [LuxCore](https://github.com/LuxCoreRender/BlendLuxCore/releases/tag/v2.11.1) | Blender Python can assemble the repeating bays directly, share materials across scenes and render with the same camera rules. A CAD interchange step would add little at icon scale. |
| Sky and dust | [FastNoise Lite](https://github.com/Auburn/FastNoiseLite), [2D space scene techniques](https://wwwtyro.net/2016/10/22/2d-space-scene-procgen.html), [domain warping](https://iquilezles.org/articles/warp/), [Skybox Editor](https://github.com/BinaryConstruct/skyboxeditor), [Spacescape](https://alexcpeterson.com/spacescape) | Write a single rectangular sky with explicit seeds. This lets the chart use a dark center and avoids loading six cube faces. |
| Interface illustration | [Inkscape](https://inkscape.org/about/), [resvg](https://github.com/linebender/resvg), [librsvg](https://gitlab.gnome.org/GNOME/librsvg), [SVGO](https://github.com/svg/svgo), [Sketch export](https://developer.sketch.com/cli/export-assets), [ImageMagick](https://imagemagick.org/formats/) | Keep ticks, gauges, selection marks and text in the existing drawing system so their positions and fills follow live data. SVG would suit a larger set of static pictograms. |
| Surface materials | [Material Maker](https://github.com/RodZill4/material-maker), [Substance Designer](https://experienceleague.adobe.com/en/docs/substance-3d-designer/using/before-you-start/overview/overview), [Painter](https://experienceleague.adobe.com/en/docs/substance-3d/bakers/getting-started/software-interface/substance-3d-painter), [Toolbag](https://docs.marmoset.co/docs/baking-attributes/), [Cycles baking](https://docs.blender.org/manual/en/latest/render/cycles/baking.html) | Vary the metal, paint and emission on faces and model the larger ridges. The visible surfaces are small enough to skip a texture atlas and a separate painting application. |

## Local comparison library

The optional `ui-workand/Index.html` opens offline. Filter by collection, game or section, then compare frames side by side. `Combined Sources.csv` records the source page, image URL where available, dimensions, file and full SHA-256 for each entry. The original manifest remains separate.

The working set contains 505 original references and 851 additions from 68 Steam galleries, for 1,356 references across 78 games, plus 202 captures from Far Claim. Four duplicate or near-duplicate candidates and seven unsuitable files were excluded during expansion. The final inventory passed file decoding, dimension and distinct SHA-256 checks. Similar images can still occur in different views or crops.

The new references carry automated section labels. A question mark marks the 176 predictions below 0.70 confidence. Review the frame before using a label as evidence. The [interface benchmark](25-interface-benchmark.md) uses ten specified examples from the original collection. All external images are local comparison material. They are excluded from Git and the game build.

**Audit 2026-12-16 (HEAD 3e03059).** Verified the four `Assets/*.png` SHA-256 digests match the text above, both `scripts/render_shipyard.py` and `scripts/render_wake.py` exist, and the `ui-workand/` bundle is excluded via `.git/info/exclude`: `Index.html` and `Combined Sources.csv` exist, with 505 original + 851 Steam-gallery additions from 68 galleries = 1,356 references across 78 non-Far-Claim games, plus 202 Far Claim captures = 1,558 rows, and 176 confidence values below 0.70. The key HEAD correction is that these four PNGs are embedded but unreferenced dead payload; runtime art is all procedural (`Procedural.cs:42-54`). Blender CLI link resolved via Keenable; remaining external tool-survey links and the duplicate/unsuitable-file exclusion count were not re-verified this pass.
