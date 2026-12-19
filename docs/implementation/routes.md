# Fresh campaign route matrix

Research 16 §4 calls for legal fresh-campaign verification of production and trade routes on seeds 41702 through 41704. The earlier full pilot used an injected influence value and unrecorded commands. The revised pilot earns influence through adjacent Freehold ports, signs two treaties under the existing SevenClaim standing condition, queues the opening miner and files current charter reward choices. Normal flight, depot transfer, paid procurement and autonomous crew deliveries supply the corridor. The production route checks a completed refinery batch and the trade route checks an independently paid shipment before both use the same late industrial base. Their corridor pledges remain distinct.

Run `dotnet run --project tests/FarClaim.Scenarios -c Release -- --matrix <output-directory>`. To isolate a blocker use `--matrix <output-directory> --route trade --seed 41704`. Each case saves its command replay and `route.json` with milestones, SHA-256, sampled minima, proof, ratification record and any failure. The fast run skips per-tick digests and redraw. Successful cases are replayed again through Core with recorded command results, milestone checkpoints, and the final digest. Desktop replay and manual save/restore are separate checks.

## Verification

The isolated Release build completed with zero warnings and errors. All six fresh campaigns passed the corrected matrix on the development Mac. Each route signed two bilateral treaties, completed its distinct corridor proof, and ratified before the recovery exercise. The flagship deliberately withdrew the selected relay's fuel, waited for the claim to lapse, and physically delivered six replacement cells. During recovery it retained custody of the withdrawn lot. The gate requires all seven original relays to be supplied and connected to Home when the restored marker is recorded. It checks them again at intervals shorter than one strategic step throughout a 20-second continuation and verifies that a reloaded campaign produces the same state. Each route then commissioned a capital and registered a hostile hit from the flagship.

The trade pilot sets a 16 t destination stock target for reserve haulers, leaving more fuel for the other relays. The production pilot still targets 28 t. Either route can replenish depleted supporting relays before recording the restored milestone, with cold onboard ice processing available when the relief convoy lacks funds for market purchases.

| Seed | Route | Sale | First crew checkpoint | First batch or paid shipment | Seven supplied | Ratified | Corridor restored | Hold complete | Capital | Hostile hit | Final SHA-256 prefix |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| 41702 | Production | 922 | 2,842 | 3,142 | 42,953 | 51,348 | 66,024 | 67,224 | 79,903 | 81,798 | 319770E68EE2 |
| 41702 | Trade | 922 | 2,842 | 11,866 | 53,624 | 62,231 | 74,404 | 75,604 | 84,787 | 87,201 | 626D4F486CF4 |
| 41703 | Production | 753 | 2,733 | 3,033 | 43,701 | 54,527 | 70,242 | 71,442 | 81,062 | 82,873 | D1CD55042AA9 |
| 41703 | Trade | 753 | 2,733 | 11,874 | 50,284 | 56,974 | 72,416 | 73,616 | 86,085 | 88,660 | 48A00741798E |
| 41704 | Production | 739 | 2,719 | 3,019 | 50,820 | 150,608 | 166,374 | 167,574 | 216,735 | 217,511 | 94D215C17391 |
| 41704 | Trade | 739 | 2,719 | 11,843 | 42,380 | 59,040 | 71,126 | 72,326 | 82,779 | 85,738 | 8CC6AEBB68F7 |

The table above is from the 19 December 2026 rerun after the broader phase suites landed; all six still pass. The 41704 production route now takes 217,511 ticks (3,625 s) versus its earlier 145,948-tick run, so its hold period is worth a fresh balance investigation even though every qualification and ratification completed normally. Times are campaign ticks at 60 Hz. The first crew checkpoint confirms a completed delivery. The outcome log, route measurements, full digests and six replay files are under `routes/<seed>-<route>/` in the verification script’s evidence folder. The matrix also records outage and claim-lapse ticks plus sampled minimum treasury, depot and crew margins. The matrix command above regenerates these files.

Earlier runs exposed stalled yard funding, a full hold during relic assay, cash attrition from direct wars and shortages when one home depot supplied every relay. The pilot now funds yard stages separately, surveys and assays reachable faces, trades against live depot and exchange quotes, procures missing capital inputs and converts reserve ice aboard the relief flagship. Separate scenarios cover military assault and capture.


## Sampled minima

The lowest personal and Home treasury balances, quantities in Home stores, and crew margins include preparation and recovery. The crew margin is the largest shortfall on any living Freehold ship at a one-second sample. The 19 December rerun closed the earlier near-zero personal-credit troughs: minimum personal credits rose from 0–3 to 11–81 across the six routes, while Home fund and stock minima stayed non-negative. A new hull awaiting recruitment can have a negative margin. The last column counts fully crewed ships during the Seven Claim hold.

| Seed | Route | Credits | Home funds | Alloy | Cells | Minimum crew margin | Minimum crewed during hold |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 41702 | production | 38 | 10000 | 16 | 8 | -6 | 5 |
| 41702 | trade | 81 | 10000 | 10 | 0 | -6 | 5 |
| 41703 | production | 11 | 10000 | 16 | 8 | -6 | 5 |
| 41703 | trade | 54 | 10000 | 10 | 0 | -6 | 5 |
| 41704 | production | 38 | 10000 | 16 | 0 | -6 | 5 |
| 41704 | trade | 81 | 10000 | 7 | 3 | -6 | 5 |
