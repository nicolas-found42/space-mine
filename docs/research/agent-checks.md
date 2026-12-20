# Research waves

Use an empty private directory per wave. Keep reports, service receipts and any licensed references outside Git. The repository helper runs offline. It reads receipts from the agent's actual tools, so it needs no provider keys.

## Before dispatch

Check the requested provider instance, model and reasoning option in the orchestrator. Give the first requested researcher only the following short task initially. Keep the other slots idle until this check succeeds. Repeat for a different provider or tool environment.

> Fetch https://www.iana.org/help/example-domains with both Keenable and TinyFish. Return a short raw excerpt from each containing example.org and documentation purposes. With jev_verify, test the single claim “Far Claim uses the seed 41702 in the example.” against “The Far Claim example uses seed 41702.” Return the first results object. Report missing tools and provider errors exactly, without keys. Do no research yet.

Check the actual run's target settings against the requested settings. Record them from the orchestrator, never from a model guessing its own identity. Save a fresh `probe.json` containing the following fields.

| Field | Source |
| --- | --- |
| `target` | Object with strings `provider`, `model`, `reasoning` from the child run |
| `keenable`, `tinyfish` | Retrieved text strings |
| `jev` | First Jev result with `claim`, `action` and `verdict` |

```sh
python3 scripts/research_wave.py preflight "$wave/probe.json" \
  --provider "$provider" --model "$model" --reasoning "$reasoning"
```

On failure, surface the missing capability and retry just that check once service is restored. A passing receipt checks the supplied data. It cannot authenticate a child or guarantee later availability.

## Evidence handoff

Each scout writes one `scout-<topic>.json` array. Use one entry per factual claim. Keep the exact supporting excerpt separate from any design inference. For code give a repository-relative path and inclusive line range. For public references use a pinned HTTPS URL and a short permitted excerpt. Keep private game images and private source text out of external verification requests.

```json
[
  {
    "source": "docs/checks.md:1-1",
    "excerpt": "# Record and replay a sortie",
    "claim": "The heading is Record and replay a sortie.",
    "inference": "Start here when investigating a replay."
  }
]
```

Run `python3 scripts/research_wave.py reconcile "$wave"` from the parent checkout. The command writes `ledger.json` with the current revision and status for each observation. It returns nonzero until every claim is resolved. Inspect stale local citations against the current implementation and verify public citations with Keenable and TinyFish. Check that the excerpts support the claims in context.

For each entry in `pending.json`, pass the value as the arguments to `jev_verify` and save the returned JSON object as `result-<key>.json`. The key covers both the claim and the evidence. Keep successful results. If a service fails, leave that result absent, reconcile again and retry only the remaining requests. Correct or narrow review items using additional source evidence. A changed claim or excerpt gets a new key. Only automatically verified claims with matching text count as resolved. Inferences remain proposals.
