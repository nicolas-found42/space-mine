using System.Linq;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class InstitutionsScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];

    public static void SettlementsDependenceTreatiesAndCommissions()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        game.State.Progress.VisitedMask |= 1 << Neighbor.Value;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 80, Ore: 20, Ice: 20);
        home.Funds = 400;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        Check.Tick(game, 6 * Second);
        var summary = game.SettlementOf(Catalog.Home);
        Check.That(summary.Population > 0 && summary.Jobs > 0 && summary.EssentialCover > 0 && summary.Employed <= summary.Jobs,
            $"Settlement did not initialize from real port activity: {summary}.");
        Check.That(!game.Settlement(Catalog.Home).WorkerTrainingFunded, "Automatic employment counted as training.");
        Check.Give(game, new TrainSettlementWorker(Catalog.Home));
        var trained = game.SettlementOf(Catalog.Home);
        Check.That(trained.Skilled >= 1, "Training did not create skilled labor.");
        var fundsBefore = home.Funds;
        var creditsBefore = game.Credits;
        Check.Give(game, new RecruitSettlementWorkers(Catalog.Home, 1));
        Check.That(home.Funds == fundsBefore - Campaign.SettlementWagePerWorker &&
            game.Credits == creditsBefore + Campaign.SettlementWagePerWorker && game.SettlementOf(Catalog.Home).Employed >= 1,
            "Settlement recruitment did not pay wages from the employer port balance.");
        home.SupplySeconds = 0;
        home.Stock = new(Cells: 0, Alloy: 80, Ore: 20, Ice: 20);
        home.MarketStock = default;
        Check.Tick(game, 7 * Second);
        var interrupted = game.SettlementOf(Catalog.Home);
        Check.That(interrupted.EssentialCover < summary.EssentialCover || interrupted.ShortageCause.Contains("Relay", StringComparison.Ordinal),
            "Interrupting relay supply did not affect settlement essential cover or cause.");
        home.SupplySeconds = 18;
        home.Stock = home.Stock.Add(Material.Cells, 40);
        Check.Tick(game, 7 * Second);
        Check.That(game.SettlementOf(Catalog.Home).EssentialCover > interrupted.EssentialCover,
            "Restored supply did not recover settlement cover.");
        var savedSettlement = Campaign.Deserialize(game.Serialize());
        Check.That(savedSettlement.Settlement(Catalog.Home).WorkerTrainingFunded, "Reload lost the training contract.");
        Check.That(savedSettlement.SettlementOf(Catalog.Home).Population == game.SettlementOf(Catalog.Home).Population,
            "Settlement record did not survive save/restore.");

        // Dependence from a settled foreign import and an enforceable embargo.
        var foreign = game.At(Neighbor);
        foreign.Port = new Port
        {
            Owner = Banner.Meridian, Facilities = Facilities.Depot | Facilities.Relay | Facilities.Exchange,
            Integrity = 170, Level = 1, SupplySeconds = 6, Funds = 500
        };
        foreign.Controller = Banner.Meridian;
        var relation = game.State.Diplomacy.First(r => r.A == Banner.Freehold && r.B == Banner.Meridian ||
            r.A == Banner.Meridian && r.B == Banner.Freehold);
        relation.Status = Relation.Neutral;
        relation.Standing = 10;
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        hauler.Sector = Catalog.Home;
        hauler.Next = Neighbor;
        hauler.TransitSeconds = 1;
        hauler.Fuel = 12;
        hauler.Cargo = new(Cells: 5);
        game.State.LatestFreightId = 1;
        hauler.Freight = new(new FreightId(1),
            new FreightTerms(Catalog.Home, Neighbor, Banner.Freehold, Banner.Meridian, Material.Cells, 5, 12, 24, 43),
            (game.State.Tick / Second + 180) * Second, FreightPhase.Loaded);
        Check.Tick(game, Second);
        var dependence = game.DependenceWith(Banner.Meridian, Material.Cells);
        Check.That(dependence.Shipments >= 1 && dependence.Tons >= 5 && dependence.ConfidencePercent < 40 &&
            dependence.Action.Contains("Tiny sample", StringComparison.Ordinal),
            $"Settled shipment did not create dependence with tiny-sample caution: {dependence}.");
        var treaty = game.QuoteTreaty(Banner.Meridian, TreatyKind.Embargo, Material.Cells, 0, 50);
        Check.That(treaty.Blocker is null, $"Embargo treaty refused: {treaty.Blocker}");
        Check.Give(game, new SignTreaty(Banner.Meridian, TreatyKind.Embargo, Material.Cells, 0, 50));
        Check.That(game.IsCommercialRestricted(Banner.Freehold, Banner.Meridian, Material.Cells) &&
            !game.IsCommercialRestricted(Banner.Freehold, Banner.Vesper, Material.Cells),
            "Embargo did not restrict only the covered material and partner.");
        foreign.Port.Stock = new(Cells: 2);
        foreign.Port.SupplySeconds = 4;
        home.Stock = new(Cells: 80);
        Check.That(game.QuoteFreight(Banner.Freehold, Catalog.Home, Neighbor, Material.Cells) is null,
            "Embargoed freight quote remained available.");
        Check.Give(game, new PayRestitution(Banner.Meridian, 15));
        Check.That(game.StandingWith(Banner.Meridian) >= 18, "Restitution did not improve standing.");

        // Foreign commission: buyer-funded escrow, delivery to recipient fleet, never Freehold control.
        game.State.Factions.First(f => f.Banner == Banner.Vesper).Credits = 3000;
        game.Local.Port!.Stock = new(Cells: 80, Alloy: 80);
        game.Local.Port.Funds = 500;
        var commissionQuote = game.QuoteForeignCommission(Catalog.Home, Hull.Rig, Banner.Vesper);
        Check.That(commissionQuote.Blocker is null && commissionQuote.Payment > 0,
            $"Foreign commission quote blocked: {commissionQuote.Blocker}");
        var buyerBefore = game.State.Factions.First(f => f.Banner == Banner.Vesper).Credits;
        Check.Give(game, new OrderCommission(Catalog.Home, Hull.Rig, Banner.Vesper));
        Check.That(game.State.Factions.First(f => f.Banner == Banner.Vesper).Credits == buyerBefore - commissionQuote.Payment &&
            game.State.ForeignCommissions!.Single().HeldCredits == commissionQuote.Payment,
            "Foreign commission did not escrow the buyer's funded payment.");
        var freeholdBefore = game.Credits;
        Check.Tick(game, 36 * Second);
        var delivered = game.State.ForeignCommissions!.Single();
        Check.That(delivered.Delivered && delivered.HeldCredits == 0 &&
            game.State.Ships.Any(s => s.Id == delivered.DeliveredShip && s.Banner == Banner.Vesper) &&
            game.Credits == freeholdBefore + commissionQuote.Payment,
            "Foreign commission did not deliver one buyer-owned hull and settle payment once.");
        var savedCommission = Campaign.Deserialize(game.Serialize());
        Check.That(savedCommission.State.ForeignCommissions!.Single().Delivered,
            "Foreign commission state did not survive save/restore.");

        // Delegation caps/reserves and post-ratification ambitions keep the ratification record immutable.
        Check.Give(game, new ConfigureDelegation(DelegationScope.Purchases, 200, 100, false, true));
        Check.That(game.DelegationAllows(DelegationScope.Purchases, 150, exclusive: false, dangerous: false) &&
            !game.DelegationAllows(DelegationScope.Purchases, 150, exclusive: true, dangerous: false) &&
            !game.DelegationAllows(DelegationScope.Purchases, 150, exclusive: false, dangerous: true) &&
            !game.DelegationAllows(DelegationScope.Purchases, 350, exclusive: false, dangerous: false),
            "Delegation did not enforce cap, reserve, danger and exclusive approvals.");
        Check.That(!game.QuoteAmbition(AmbitionKind.ProfitableGate).Eligible,
            "Post-ratification ambition unlocked before victory.");
        game.State.Progress.Won = true;
        game.State.RatificationPath = RatificationPath.SevenClaim;
        Check.That(game.QuoteAmbition(AmbitionKind.RestoredRegion).Eligible, "Ambition unavailable after ratification.");
        Check.Give(game, new SelectAmbition(AmbitionKind.RestoredRegion));
        Check.That(game.State.Ambitions!.Single().Kind == AmbitionKind.RestoredRegion &&
            game.State.RatificationRecord is null, "Ambition selection altered the ratification receipt.");
        Check.That(Enum.GetValues<CrisisKind>().Count(k => k != CrisisKind.None) >= 8 &&
            game.Execute(new TriggerCrisis(CrisisKind.FluxStorm, Catalog.Home)).Ok,
            "Eight emergency kinds or post-ratification crisis trigger failed.");
        var savedAmbition = Campaign.Deserialize(game.Serialize());
        Check.That(savedAmbition.State.Ambitions!.Single().Kind == AmbitionKind.RestoredRegion,
            "Ambition did not survive save and restore.");
    }
}
