# Fresh campaign route matrix

Research 16 §4 calls for legal fresh-campaign verification of production and trade routes on seeds 41702 through 41704. The earlier full pilot used an injected influence value and unrecorded commands. The revised pilot earns influence through adjacent Freehold ports, signs two treaties under the existing SevenClaim standing condition, queues the opening miner and files current charter reward choices. Normal flight, depot transfer, paid procurement and autonomous crew deliveries supply the corridor. The production route checks a completed refinery batch and the trade route checks an independently paid shipment before both use the same late industrial base. Their corridor pledges remain distinct.

Run `dotnet run --project tests/FarClaim.Scenarios -c Release -- --matrix <output-directory>`. To isolate a blocker use `--matrix <output-directory> --route trade --seed 41704`. Each case saves its command replay and `route.json` with milestones, SHA-256, sampled minima, proof, ratification record and any failure. The fast run skips per-tick digests and redraw. Successful cases are replayed again through Core with recorded command results, milestone checkpoints, and the final digest. Desktop replay and manual save/restore are separate checks.

## Verification

The isolated Release build completed with zero warnings and errors. All six fresh campaigns passed the corrected matrix on the development Mac. Each route signed two bilateral treaties, completed its distinct corridor proof, and ratified before the recovery exercise. The flagship deliberately withdrew the selected relay's fuel, waited for the claim to lapse, and physically delivered six replacement cells. During recovery it retained custody of the withdrawn lot. The gate requires all seven original relays to be supplied and connected to Home when the restored marker is recorded. It checks them again at intervals shorter than one strategic step throughout a 20-second continuation and verifies that a reloaded campaign produces the same state. Each route then commissioned a capital and registered a hostile hit from the flagship.

The trade pilot sets a 16 t destination stock target for reserve haulers, leaving more fuel for the other relays. The production pilot still targets 28 t. Either route can replenish depleted supporting relays before recording the restored milestone, with cold onboard ice processing available when the relief convoy lacks funds for market purchases.

| Seed | Route | Sale | First crew checkpoint | First batch or paid shipment | Seven supplied | Ratified | Corridor restored | Hold complete | Capital | Hostile hit | Final SHA-256 prefix |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| 41702 | Production | 958 | 2,878 | 3,178 | 57,059 | 63,660 | 72,053 | 73,253 | 91,350 | 94,009 | 03636A09A3F5 |
| 41702 | Trade | 958 | 2,878 | 11,117 | 54,858 | 67,560 | 74,369 | 75,569 | 92,287 | 97,476 | 459CC5EAEC6A |
| 41703 | Production | 779 | 2,759 | 3,119 | 54,197 | 62,280 | 69,229 | 70,429 | 80,875 | 83,513 | 82004112DC5A |
| 41703 | Trade | 779 | 2,759 | 11,145 | 52,505 | 58,380 | 69,902 | 71,102 | 87,440 | 88,544 | AF5812501E40 |
| 41704 | Production | 758 | 2,738 | 3,098 | 82,266 | 91,200 | 108,298 | 109,498 | 143,011 | 145,948 | 416D2FF6F414 |
| 41704 | Trade | 758 | 2,738 | 11,156 | 62,434 | 70,800 | 80,112 | 81,312 | 97,141 | 98,322 | FA487149B5A8 |

Times are campaign ticks at 60 Hz. The first crew checkpoint confirms a completed delivery. The outcome log, route measurements, full digests and six replay files are under `routes/<seed>-<route>/` in the verification script’s evidence folder. The matrix also records outage and claim-lapse ticks plus sampled minimum treasury, depot and crew margins. The matrix command above regenerates these files.

Earlier runs exposed stalled yard funding, a full hold during relic assay, cash attrition from direct wars and shortages when one home depot supplied every relay. The pilot now funds yard stages separately, surveys and assays reachable faces, trades against live depot and exchange quotes, procures missing capital inputs and converts reserve ice aboard the relief flagship. Separate scenarios cover military assault and capture.


## Sampled minima

The lowest personal and Home treasury balances, quantities in Home stores, and crew margins include preparation and recovery. The crew margin is the largest shortfall on any living Freehold ship at a one-second sample. A new hull awaiting recruitment can have a negative margin. The last column counts fully crewed ships during the Seven Claim hold.

| Seed | Route | Credits | Home funds | Alloy | Cells | Minimum crew margin | Minimum crewed during hold |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 41702 | production | 3 | 10000 | 3 | 6 | -6 | 5 |
| 41702 | trade | 0 | 10000 | 4 | 0 | -6 | 5 |
| 41703 | production | 0 | 10000 | 16 | 2 | -6 | 5 |
| 41703 | trade | 1 | 10000 | 4 | 7 | -6 | 5 |
| 41704 | production | 0 | 10000 | 16 | 4 | -6 | 5 |
| 41704 | trade | 2 | 10000 | 10 | 5 | -6 | 5 |
