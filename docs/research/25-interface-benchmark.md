# Far Claim interface benchmark

## Results

Three research agents compared ten sets of screenshots across cockpit, strategy and economy tasks. Each question received one domain review. The threshold applies to every question separately. This is a visual judgment of these frames. A timed usability study or unaided player test would measure something different.

| Sample | Review mean | At least 0.85 | Lowest | Jev mean | Jev at least 0.85 |
|---|---:|---:|---:|---:|---:|
| Commercial examples | 0.8230 | 32/50 | 0.00 | 0.8136 | 20/50 |
| Far Claim 837ec73 | 0.8424 | 39/50 | 0.00 | 0.8625 | 32/50 |
| Far Claim c7dd9a2 | 0.9320 | 50/50 | 0.85 | 0.8813 | 35/50 |

## Why these examples

[Frontier’s 2023 strategic report, page 25](https://frontier-drupal.s3-eu-west-1.amazonaws.com/production/frontier-corp/s3fs-public/annual-report-downloads/Strategic%20Report%202023.pdf#page=25) reports more than 5.1 million base game units for Elite Dangerous. [Paradox’s first half 2021 report](https://www.paradoxinteractive.com/investors/financial-reports/interim-report-january-june-2021) puts Stellaris above four million. [ROCKFISH reported over 400,000 copies of Everspace 2](https://gamespress.com/Shoot-for-the-Moon-Land-Among-the-Stars-EVERSPACE-2s-Console-Launch-Bl) separately from subscription players. Those are dated milestones with different reporting periods. We used them to identify established games in the genre. They cannot establish an all-time ranking or a causal link between an interface and sales.

The comparison also uses specialist screens from X4, Endless Space 2 and EVE. We matched the task where possible. The camera, screen density, aspect ratio and state differ between games. An external screen can score poorly on a criterion that its game solves elsewhere. Scores describe the selected frames only.

## Method

The 50 questions and the distinction between direct review and the visual model check were recorded before the redesign. Direct review anchors are 0 for absent, 0.50 for partial, 0.70 for usable with clear weaknesses, 0.85 for polished with minor weaknesses, 0.95 for strong and 1 for exceptional. Reviewers could use intermediate values. Their domain assignments were separate and the review was unblinded. Borderline results merit a second look.

For the separate Jev 1.14 check we sent one frame at a time with the five questions below, asking how clearly each feature comes through. Anchors were absent, partial or clear. The last column reports the returned scores divided by two, in commercial / before / after order. The original commercial control cleared 0.85 on only 20 questions and the starting build on 32. We kept this check as a diagnostic and did not tune its scale or substitute its results for direct review. Counts use unrounded scores. Small differences between grades are uncertain.

Use a Release build of the desktop project with `FAR_CLAIM_CAPTURE_SIZE=1440x810` and `--capture <empty-directory>`. Match the PNG stem in each section to its reference. Commercial inputs were rendered with a 1,440 px bounding box preserving proportions for the model. All ten reviewed game PNGs matched the final capture byte for byte. The reference gallery is local research material and excluded from the game and repository. The benchmark captures are from revisions `837ec73` and `c7dd9a2` (pre-16-Dec, historical); `README.md` at HEAD also lists capture sizes `1440x810`, `1280x560`, `820x700`, dense profiles `1920x1200`, `1920x900`, `1600x1320`, and `FAR_CLAIM_REDUCED_CAPTURE=1` / `FAR_CLAIM_COMPACT_CAPTURE=1`, while the UI has since changed (dedicated Settings deck, F6 Atlas, F11 display modes, 42 marks, all-procedural art).

### Approach to port

Compare `01-cockpit` with [Elite Dangerous · Cockpit approach to a station](https://store.steampowered.com/app/359320/). The cyan berth ring is clear against amber station hardware. The player silhouette still competes with the exchange at launch. Elite gives stronger foreground depth.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 1 | The scene has convincing spatial depth from foreground to distant space. | 1.00 | 0.70 | 0.85 | 0.975 / 0.930 / 0.915 |
| 2 | A recognisable vessel or cockpit silhouette anchors the composition. | 0.95 | 0.85 | 0.85 | 0.755 / 0.725 / 0.675 |
| 3 | The pilot's central view remains clear of large fixed menus. | 1.00 | 1.00 | 1.00 | 0.880 / 0.800 / 0.790 |
| 4 | Illuminated navigational marks are distinct from physical scenery. | 0.85 | 0.85 | 0.95 | 0.950 / 0.840 / 0.900 |
| 5 | The flight instruments feel like purpose-built spacecraft hardware. | 1.00 | 0.70 | 0.85 | 0.960 / 0.875 / 0.890 |

### Thermal warning

Compare `07-hot-helm` with [Everspace 2 · Cockpit dashboard under fire: Beam Laser and missile readouts](https://playcraft.space/gallery/everspace-2/cockpit-dashboard-fire-beam/). The warning triangle and thrust loss percentage explain a full heat gauge. The large primary action still competes for attention.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 6 | Vital status is grouped in identifiable instruments. | 0.85 | 0.85 | 0.95 | 0.745 / 0.890 / 0.855 |
| 7 | An urgent state stands out against routine information. | 0.85 | 0.70 | 0.95 | 0.800 / 0.475 / 0.880 |
| 8 | The relative fill of the status gauges can be read at a glance. | 0.85 | 0.85 | 0.95 | 0.825 / 0.910 / 0.910 |
| 9 | A numeric status reading is legible beside its context. | 0.70 | 0.95 | 0.95 | 0.805 / 0.905 / 0.925 |
| 10 | Small instrument text sits on a backdrop with strong contrast. | 0.70 | 0.85 | 0.85 | 0.630 / 0.740 / 0.740 |

### Claim network

Compare `02-atlas` with [Stellaris · Galaxy map with outliner](https://playcraft.space/gallery/stellaris/galaxy-map-outliner/). Unbroken lanes cross the background dust clearly. Faction glyphs and color identify ownership. Stellaris communicates continuous borders more strongly.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 11 | The star chart is the dominant work area. | 0.95 | 0.95 | 0.95 | 0.895 / 0.905 / 0.905 |
| 12 | Linked systems are readable as a network. | 0.85 | 0.85 | 0.95 | 0.920 / 0.910 / 0.940 |
| 13 | Territorial identities are visually differentiated. | 0.95 | 0.85 | 0.85 | 0.940 / 0.780 / 0.820 |
| 14 | The chart has a convincing astronomical background. | 0.95 | 0.50 | 0.95 | 0.890 / 0.715 / 0.865 |
| 15 | Information beside the chart leaves the network visible. | 0.95 | 0.95 | 0.95 | 0.645 / 0.690 / 0.765 |

### Market overlay

Compare `03-markets` with [Endless Space 2 · Galaxy map: Leran system with constellation links and influence zone](https://playcraft.space/gallery/endless-space-2/galaxy-map-leran/). The double ring locates the pilot. Prices sit below backed names. Filled tabs identify both the active map and its commodity.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 16 | Navigation layers are visually separated from the map. | 0.85 | 0.95 | 0.95 | 0.640 / 0.820 / 0.830 |
| 17 | The selected location is identifiable by a distinctive marker. | 0.95 | 0.85 | 0.95 | 0.825 / 0.895 / 0.920 |
| 18 | Major map labels remain distinct from route lines. | 0.95 | 0.85 | 0.95 | 0.795 / 0.890 / 0.870 |
| 19 | Secondary map values are subordinate to location names. | 0.95 | 0.85 | 0.95 | 0.630 / 0.745 / 0.760 |
| 20 | The active view is distinguished from adjacent options. | 0.85 | 0.85 | 0.95 | 0.705 / 0.940 / 0.945 |

### Fleet registry

Compare `106-paused-fleet` with [Endless Space 2 · Fleet management roster and ship list](https://steamcdn-a.akamaihd.net/steam/apps/392110/manuals/ES2_PC_OM_JAN_2018_210x297_UK_HR.PDF?t=1533630261#page=49). The active registry, large name and illustrated bay lead into a labeled condition strip. The dense campaign totals take a second look.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 21 | The roster is distinct from the working area. | 0.88 | 0.95 | 0.96 | 0.810 / 0.965 / 0.965 |
| 22 | A recognizable ship image gives the page a visual focal point. | 0.93 | 0.67 | 0.92 | 0.985 / 0.965 / 0.880 |
| 23 | The selected vessel or fleet has a prominent name. | 0.67 | 0.96 | 0.97 | 0.910 / 0.995 / 0.995 |
| 24 | Operating statistics are arranged into scannable groups. | 0.82 | 0.92 | 0.91 | 0.870 / 0.930 / 0.925 |
| 25 | Available management actions stand apart from static readouts. | 0.80 | 0.88 | 0.95 | 0.725 / 0.820 / 0.875 |

### Exchange

Compare `51-exchange-keyboard-focus` with [X4: Foundations · Trade window: Mercury Vanguard at the ZYA Split War Forge](https://playcraft.space/gallery/x4-foundations/trade-window-mercury-vanguard/). Commodity silhouettes repeat beside the quotes. Headings align with rows and a boxed transaction area keeps the selected quantity and direction together.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 26 | The exchange or trade context is immediately recognizable. | 0.82 | 0.96 | 0.97 | 0.985 / 0.995 / 0.995 |
| 27 | Rows permit comparison of commodity values. | 0.77 | 0.88 | 0.95 | 0.890 / 0.910 / 0.935 |
| 28 | An item can be recognized by an icon as well as text. | 0.00 | 0.96 | 0.97 | 0.705 / 0.805 / 0.850 |
| 29 | Quantities are visually aligned with headings. | 0.74 | 0.89 | 0.93 | 0.765 / 0.860 / 0.845 |
| 30 | The transaction controls form a distinct group. | 0.76 | 0.88 | 0.94 | 0.910 / 0.920 / 0.940 |

### Refit

Compare `06-loaded-refit` with [X4: Foundations · Ship outfitting: medium engines for the Jian (NCL-097)](https://playcraft.space/gallery/x4-foundations/ship-outfitting-medium-engines/). Power, mass and exact shortfalls sit beside the action. The schematic preview gives less surface detail than the X4 model.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 31 | A ship or part preview anchors the outfitting view. | 0.96 | 0.83 | 0.87 | 0.950 / 0.835 / 0.840 |
| 32 | The selected configuration is identified by name. | 0.76 | 0.95 | 0.96 | 0.735 / 0.885 / 0.865 |
| 33 | Equipment options form a scannable list or grid. | 0.86 | 0.91 | 0.92 | 0.975 / 0.960 / 0.970 |
| 34 | Resource constraints are visible alongside the equipment. | 0.82 | 0.83 | 0.92 | 0.835 / 0.980 / 0.980 |
| 35 | Changes can be made through visually distinct controls. | 0.81 | 0.88 | 0.96 | 0.685 / 0.810 / 0.795 |

### Charters

Compare `04-charters` with [Stellaris · Event window over a star system](https://playcraft.space/gallery/stellaris/event-window-star-system/). The mining vignette anchors the selected Passage. Open work and unfiled rewards stand out above the locked list.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 36 | A prominent heading identifies the current subject. | 0.80 | 0.95 | 0.96 | 0.910 / 0.980 / 0.980 |
| 37 | The primary decision is visually distinguished from supporting context. | 0.85 | 0.72 | 0.92 | 0.865 / 0.865 / 0.875 |
| 38 | Contextual illustration establishes the setting of the decision. | 0.96 | 0.00 | 0.91 | 0.805 / 0.775 / 0.815 |
| 39 | Key figures or rewards are distinguished from long text. | 0.00 | 0.77 | 0.97 | 0.455 / 0.830 / 0.940 |
| 40 | The page has a clear reading order from heading to actions. | 0.94 | 0.88 | 0.94 | 0.830 / 0.905 / 0.900 |

### Mining

Compare `113-belt` with [Stellaris · Planet management window](https://playcraft.space/gallery/stellaris/planet-management-window/). An instrument reticle picks out the active rock. The three main columns are easy to locate, though several secondary panels compete for attention.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 41 | Resource management reads as part of a space game. | 0.95 | 0.70 | 0.95 | 0.965 / 0.985 / 0.980 |
| 42 | The working area has a clear regional hierarchy. | 0.85 | 0.85 | 0.85 | 0.835 / 0.970 / 0.965 |
| 43 | Resource totals are associated with recognizable symbols or units. | 0.85 | 0.85 | 0.95 | 0.825 / 0.870 / 0.895 |
| 44 | The chosen workspace is distinguished from other workspaces. | 0.70 | 0.85 | 0.95 | 0.680 / 0.860 / 0.910 |
| 45 | Operational details remain legible against layered surfaces. | 0.70 | 0.95 | 0.95 | 0.785 / 0.865 / 0.885 |

### Tactical field

Compare `05-tactical-battle` with [EVE Online · Tactical overlay: range rings over a fleet at a station](https://playcraft.space/gallery/eve-online/tactical-overlay-range-rings/). Range rings and leaders keep the middle clear. Small contacts are harder to separate in a tight cluster. The captured state shows contact management with no hostiles, so it provides limited evidence about threat priority.

| # | Criterion | Example | Before | After | Jev E / B / A |
|---:|---|---:|---:|---:|---|
| 46 | Spacecraft or contact symbols are distinguishable from the background. | 0.85 | 0.85 | 0.85 | 0.880 / 0.860 / 0.835 |
| 47 | Tactical marks convey positions in the play area. | 0.95 | 0.85 | 0.95 | 0.805 / 0.865 / 0.865 |
| 48 | The control panels leave a usable central field. | 0.85 | 1.00 | 1.00 | 0.765 / 0.830 / 0.815 |
| 49 | Combat information is organized by visual priority. | 0.70 | 0.85 | 0.85 | 0.535 / 0.780 / 0.805 |
| 50 | The scene retains a coherent palette despite many contacts. | 0.85 | 0.95 | 0.95 | 0.795 / 0.870 / 0.845 |

**Audit 2026-12-16 (HEAD 3e03059).** All ten referenced gallery frames exist at `ui-workand/Far Claim/` (`01-cockpit.png` … `113-belt.png`), and the 1440×810 capture instruction agrees with `README.md`; the benchmark revisions `837ec73` and `c7dd9a2` are historical pre-16-Dec builds, so the before/after scores do not describe HEAD's dedicated Settings deck, F6 Atlas, F11 display modes, 42 marks or all-procedural art. The Frontier/Paradox milestone pages resolved via Keenable this pass and the Everspace 2 release (2 Oct 2023) still states more than 400,000 copies (Jev-verified 1.00 against the gamespress excerpt); the remaining sales figures and external links were not re-checked, and the ten reviewed PNG hashes were not re-computed. Not verified this pass: Frontier/Paradox sales numbers and external PlayCraft/Steam references beyond link resolution.
