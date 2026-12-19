namespace FarClaim.Core;

public enum CorridorEvidence { FrontierDelivery, ReserveEndurance }
public readonly record struct CorridorOffer(CorridorEvidence Mode, SectorId First, SectorId Second);
public sealed record CorridorProof(CorridorOffer Offer, ShipId? Carrier = null, int InHold = 0, int InDepot = 0,
    bool FirstRecharged = false, bool SecondRecharged = false);

public sealed partial class Campaign
{
    private const int ProofLot = 2;
    private const int ProofRelayMinimum = 6;

    public IReadOnlyList<SectorId> CorridorProofRelays()
    {
        var eligible = CorridorWitnessSectors();
        if (!HasCorridorProofMinimum(eligible)) return Array.Empty<SectorId>();
        return State.Sectors.Where(s => eligible.Contains(s.Id.Value)).Select(s => s.Id).ToArray();
    }

    public IReadOnlyList<SectorId> CorridorProofRoute(CorridorOffer offer)
    {
        if (!ProofEndpointsInCorridor(offer) || offer.First == offer.Second) return Array.Empty<SectorId>();
        var component = CorridorWitnessSectors();
        var predecessor = new Dictionary<SectorId, SectorId> { [offer.First] = offer.First };
        var pending = new Queue<SectorId>();
        pending.Enqueue(offer.First);
        while (pending.TryDequeue(out var at) && !predecessor.ContainsKey(offer.Second))
        {
            foreach (var neighbor in Network.Neighbors(at))
                if (component.Contains(neighbor.Value) && predecessor.TryAdd(neighbor, at))
                    pending.Enqueue(neighbor);
        }
        if (!predecessor.ContainsKey(offer.Second)) return Array.Empty<SectorId>();
        var route = new List<SectorId>();
        for (var at = offer.Second; at != offer.First; at = predecessor[at]) route.Add(at);
        route.Add(offer.First);
        route.Reverse();
        return route;
    }

    public CorridorOffer? QuoteCorridorProof(CorridorEvidence mode)
    {
        if (!Enum.IsDefined(mode)) return null;
        var eligible = CorridorWitnessSectors();
        if (!HasCorridorProofMinimum(eligible)) return null;
        var supplier = eligible.Contains(Catalog.Home.Value) ? Catalog.Home :
            new SectorId(eligible.LowestIndex);
        Span<int> depth = stackalloc int[Catalog.SectorCount];
        depth.Fill(-1);
        Span<SectorId> pending = stackalloc SectorId[Catalog.SectorCount];
        pending[0] = supplier;
        depth[supplier.Value] = 0;
        var count = 1;
        for (var i = 0; i < count; i++)
        {
            var at = pending[i];
            foreach (var lane in Network.Lanes)
            {
                var adjacent = lane.A == at ? lane.B : lane.B == at ? lane.A : new SectorId(-1);
                if (!Valid(adjacent) || !eligible.Contains(adjacent.Value) || depth[adjacent.Value] >= 0) continue;
                depth[adjacent.Value] = depth[at.Value] + 1;
                pending[count++] = adjacent;
            }
        }
        return mode == CorridorEvidence.FrontierDelivery ? new(mode, supplier, pending[count - 1]) :
            new(mode, pending[count - 2], pending[count - 1]);
    }

    private SectorMask CorridorWitnessSectors(bool fullySupplied = false)
    {
        var remaining = default(SectorMask);
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay) && port.Integrity > 0 &&
                (!fullySupplied || sector.Controller == Banner.Freehold && !IsCorridorContested(sector.Id) && port.SupplySeconds > 0))
                remaining = remaining.With(sector.Id.Value);
        var best = default(SectorMask);
        while (!remaining.IsZero)
        {
            var group = SectorMask.Bit(remaining.LowestIndex);
            SectorMask scan;
            do
            {
                scan = group;
                foreach (var lane in Network.Lanes)
                {
                    var a = SectorMask.Bit(lane.A.Value);
                    var b = SectorMask.Bit(lane.B.Value);
                    if (!(group & a).IsZero) group |= b & remaining;
                    if (!(group & b).IsZero) group |= a & remaining;
                }
            } while (group != scan);
            remaining &= ~group;
            if (group.Count > best.Count) best = group;
        }
        return best;
    }

    private static bool HasCorridorProofMinimum(SectorMask eligible) =>
        eligible.Count >= ProofRelayMinimum;

    private ActionResult SelectCorridorProof(PledgeCorridor command)
    {
        var progress = State.Progress;
        if (!CanPledgeCorridorProof())
            return ActionResult.Reject("The pledge is fixed while the corridor hold continues.");
        var current = new CorridorOffer(command.Mode, command.First, command.Second);
        if (!Enum.IsDefined(command.Mode) || command.First == command.Second ||
            !HasCorridorProofMinimum(CorridorWitnessSectors()) || !ProofEndpointsInCorridor(current))
            return ActionResult.Reject("Choose two distinct live Freehold relays in the largest corridor of at least six relay ports.");
        progress.CorridorProof = new(current);
        progress.RequiresCorridorProof = true;
        return ActionResult.Accept(command.Mode == CorridorEvidence.FrontierDelivery ?
            $"Pledged two cells from {Catalog.Sector(current.First).Name} to {Catalog.Sector(current.Second).Name}." :
            $"Pledged actual recharges at {Catalog.Sector(current.First).Name} and {Catalog.Sector(current.Second).Name}.");
    }

    public bool CorridorCertified()
    {
        if (!State.Progress.RequiresCorridorProof) return true;
        if (State.Progress.CorridorProof is not { SecondRecharged: true } proof ||
            proof.Offer.Mode == CorridorEvidence.ReserveEndurance && !proof.FirstRecharged) return false;
        return ProofEndpointsInCorridor(proof.Offer, fullySupplied: true);
    }

    public bool CanPledgeCorridorProof() => !State.Progress.Won &&
        (State.Progress.CampaignHolds == 0 || State.Progress.CorridorProof is not { } proof || !ProofEndpointsInCorridor(proof.Offer));

    public bool ProofEndpointsInCorridor(CorridorOffer offer, bool fullySupplied = false)
    {
        if (!Valid(offer.First) || !Valid(offer.Second)) return false;
        var corridor = CorridorWitnessSectors(fullySupplied);
        var endpoints = SectorMask.Bit(offer.First.Value) | SectorMask.Bit(offer.Second.Value);
        return (corridor & endpoints) == endpoints;
    }

    private void ResetCorridorWitness()
    {
        if (State.Progress.CorridorProof is { } proof) State.Progress.CorridorProof = new(proof.Offer);
    }

    private void TrackProofPickup(Ship ship, SectorId at, Material material, int units)
    {
        if (material != Material.Cells || units < ProofLot || ship.Banner != Banner.Freehold ||
            State.Progress.CorridorProof is not { Offer.Mode: CorridorEvidence.FrontierDelivery, Carrier: null, InDepot: 0,
                SecondRecharged: false } proof || proof.Offer.First != at) return;
        if (ship.Id != State.Flagship && ship.Shipment?.Destination != proof.Offer.Second &&
            ship.Freight?.Terms.Destination != proof.Offer.Second) return;
        State.Progress.CorridorProof = proof with { Carrier = ship.Id, InHold = ProofLot };
    }

    private void TrackProofDischarge(Ship ship, SectorId at, Material material, int amount, bool intoDepot)
    {
        if (amount <= 0 || material != Material.Cells || State.Progress.CorridorProof is not { Offer.Mode: CorridorEvidence.FrontierDelivery,
            InHold: > 0 } proof || proof.Carrier != ship.Id) return;
        var take = Math.Min(amount, proof.InHold);
        var arrived = intoDepot && proof.Offer.Second == at ? take : 0;
        var total = proof.InHold - take + proof.InDepot + arrived;
        State.Progress.CorridorProof = total < ProofLot ? new(proof.Offer) :
            proof with { InHold = proof.InHold - take, InDepot = proof.InDepot + arrived };
    }

    private void TrackProofDepotUse(Port port)
    {
        if (State.Progress.CorridorProof is { Offer.Mode: CorridorEvidence.FrontierDelivery, InDepot: > 0,
            SecondRecharged: false } proof && ReferenceEquals(At(proof.Offer.Second).Port, port) &&
            port.Stock.Cells < proof.InDepot) State.Progress.CorridorProof = new(proof.Offer);
    }

    private void WitnessRelayRecharge(Sector sector, Port port)
    {
        if (port.Owner != Banner.Freehold || State.Progress.CorridorProof is not { } proof) return;
        if (proof.Offer.Mode == CorridorEvidence.ReserveEndurance && proof.Offer.First == sector.Id && !proof.FirstRecharged)
            State.Progress.CorridorProof = proof with { FirstRecharged = true };
        if (proof.Offer.Second == sector.Id && !proof.SecondRecharged &&
            (proof.Offer.Mode == CorridorEvidence.ReserveEndurance || proof.InDepot >= ProofLot && proof.InHold == 0))
            State.Progress.CorridorProof = proof with { SecondRecharged = true };
    }
}
