# Fresh campaign route matrix

Research 16 §4 calls for legal fresh-campaign verification of production and trade routes on seeds 41702 through 41704. The earlier full pilot used an injected influence value and unrecorded commands. The revised pilot earns influence through adjacent Freehold ports, signs two treaties under the existing SevenClaim standing condition, queues the opening miner and files current charter reward choices. Normal flight, depot transfer, paid procurement and autonomous crew deliveries supply the corridor. The production route checks a completed refinery batch and the trade route checks an independently paid shipment before both use the same late industrial base. Their corridor pledges remain distinct.

Run `dotnet run --project tests/FarClaim.Scenarios -c Release -- --matrix <output-directory>`. To isolate a blocker use `--matrix <output-directory> --route trade --seed 41704`. Each case saves its command replay and `route.json` with milestones, SHA-256, sampled minima, proof, ratification record and any failure. The fast run skips per-tick digests and redraw. Successful cases are replayed again through Core and compared at the final digest. Desktop replay and manual save/restore are separate checks.

## Verification

The isolated Release build completed with zero warnings and errors. All six fresh campaigns passed the full matrix on the development Mac. Each route signed two bilateral treaties, completed its distinct corridor proof, recorded a real ratification, restored a deliberately unsupported relay with six replacement cells while retaining custody of the withdrawn lot, held the recovered relay for another 20 seconds, commissioned a capital and registered a hostile ship hit from the flagship after ratification. Replaying each exact input and command stream reproduced its final SHA-256. The recovery exercise used a relay outage and manual delivery.

| Seed | Route | Sale | Crew delivery checkpoint | First batch or paid shipment | Seven supplied | Ratified | Relay restored | Capital | Hostile hit | Final SHA-256 prefix |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| 41702 | Production | 958 | 2,878 | 3,178 | 57,059 | 63,660 | 72,053 | 91,350 | 94,009 | 03636A09A3F5 |
| 41702 | Trade | 958 | 2,878 | 11,117 | 54,858 | 67,560 | 79,407 | 99,838 | 101,385 | B85744D0A43D |
| 41703 | Production | 779 | 2,759 | 3,119 | 54,197 | 62,280 | 69,229 | 80,875 | 83,513 | 82004112DC5A |
| 41703 | Trade | 779 | 2,759 | 11,145 | 51,056 | 58,380 | 68,909 | 84,008 | 84,943 | ABAB20F267EC |
| 41704 | Production | 758 | 2,738 | 3,098 | 82,266 | 91,200 | 100,932 | 142,960 | 149,885 | 631EA403A09F |
| 41704 | Trade | 758 | 2,738 | 11,156 | 62,427 | 70,800 | 79,014 | 97,354 | 99,375 | F390FCC1A262 |

Times are campaign ticks at 60 Hz. The crew checkpoint confirms a completed delivery. The outcome log, route measurements, full digests and six replay files are available under `/tmp/farclaim-route-matrix-15` on the development host. The matrix also records timestamps for the outage, claim lapse and stable recovery, plus the sampled minimum treasury, depot and crew margins. File paths can be reproduced with the matrix command above.

Earlier turns exposed stalled yard funding, a full hold during relic assay, cash attrition from direct wars and shortages when one home depot supplied every relay. The pilot now funds yard stages separately, surveys and assays across actual reachable faces, trades from live depot and exchange quotes, procures missing capital inputs, and converts reserve ice aboard the relief flagship. Separate narrow tests still cover assault and capture.
