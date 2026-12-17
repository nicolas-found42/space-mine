# Systems added in the far-claim branch

This branch extends the campaign with career records, useful sensor hubs, automated gate traffic, shared standing terms, relic experiments, supply opportunities, agreements, observations, insurance, discovery sites, technology projects, settlements, foreign commissions and post-ratification ambitions.

## Player-facing surfaces

- **Embassy (Atlas)** shows standing terms (supplier preference, bond per tonne, transit discount, tender status), the previous incident, the next opportunity and the recovery action. `SendGoodwillMission` recovers standing above the embargo threshold without needing the blocked contract.
- **Workshop → Blueprint Lab** shows the Relic experiment quote (forgone Exchange bid versus projected material savings) and starts or cancels a lab run at the supplied home port.
- **Fleet Command** explains that Requisition Convoy now mobilises a real supplier carrier and travels physically to the target depot.
- **Charter Office → COMPANY OPERATIONS** exposes six tabs (Freight, Discovery, Industry, Diplomacy, People, Frontier) with player actions for opportunities, agreements, reports, insurance, sites, technology, artifacts, officer rescue, settlements, industry, foreign commissions, treaties, joint projects, delegation, evacuations, incidents, strippers, drydocks and post-ratification ambitions. Every action reports refusal or settlement inline.
- **Charter Office / reports** expose settled company records; scripted scenarios exercise opportunity, privilege, agreement, report, site, technology, artifact, rescue, treaty and commission workflows.

## Safety of existing saves

The envelope is save version 12 with additive migration: version 10 and 11 slots remain loadable. New state is nullable/defaulted and validated for bounds, identities and references on load. Relics remain tradable cargo and `RelicKind` remains a unique collectible; moving an artifact never refreshes the shared Triumph cooldown.
