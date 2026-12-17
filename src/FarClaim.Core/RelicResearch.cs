using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed class RelicLabRun
{
    public SectorId Port { get; set; }
    public Hull Hull { get; set; }
    public int Relics { get; set; }
    public int Fee { get; set; }
    public int Data { get; set; }
    public long Started { get; set; }
    public long Ready { get; set; }
}

public readonly record struct RelicExperimentQuote(SectorId Port, Hull Hull, int Relics, int Fee, int Data,
    int Seconds, int ExchangeBid, int ProjectedSavings, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RelicLabRun? RelicLab { get; set; }
}

public sealed partial class Campaign
{
    public const int RelicExperimentLot = 3;
    public const int RelicExperimentFee = 150;
    public const int RelicExperimentData = 25;
    public const long RelicExperimentTicks = 45L * TicksPerSecond;

    public RelicLabRun? ActiveRelicLab => State.RelicLab;

    public RelicExperimentQuote QuoteRelicExperiment(SectorId port, Hull hull)
    {
        var exchangeBid = 0;
        var savings = 0;
        if (Valid(port) && At(port).Port is { } place && place.Has(Facility.Exchange))
            exchangeBid = Market(port, Material.Relics).Bid * RelicExperimentLot;
        string? blocker = null;
        if (!Enum.IsDefined(hull)) blocker = "Choose a valid hull for the experimental run.";
        else if (!Valid(port) || At(port).Port is not { Owner: Banner.Freehold, Integrity: > 0 } owned ||
            !Supplied(port)) blocker = "Select a supplied Freehold port for the relic laboratory.";
        else if (State.RelicLab is { } active) blocker = $"The laboratory is already running an experiment for {Catalog.Ship(active.Hull).Name}.";
        else if (HullBlueprint(hull) is { IsOriginal: true })
            blocker = $"{Catalog.Ship(hull).Name} already has a registered original blueprint; no experimental run is needed.";
        else if (owned.Stock.Relics < RelicExperimentLot)
            blocker = $"Research needs a reserved lot of {RelicExperimentLot} t assayed Relics at {Catalog.Sector(port).Name}.";
        else if (Credits < RelicExperimentFee)
            blocker = $"Research needs {RelicExperimentFee} cr.";
        else if ((State.Governance?.OperationalData ?? 0) < RelicExperimentData)
            blocker = $"Research needs {RelicExperimentData} Operational Data.";
        if (Enum.IsDefined(hull)) savings = ProjectedRelicSavings(hull);
        return new(port, hull, RelicExperimentLot, RelicExperimentFee, RelicExperimentData,
            (int)(RelicExperimentTicks / TicksPerSecond), exchangeBid, savings, blocker);
    }

    private int ProjectedRelicSavings(Hull hull)
    {
        var baseline = HullInputs(hull, null, HullBlueprint(hull)?.MaterialEfficiency ?? 0);
        var copy = HullInputs(hull, null, CopyMaterialEfficiency);
        var savedAlloy = Math.Max(0, baseline.Alloy - copy.Alloy);
        var savedCells = Math.Max(0, baseline.Cells - copy.Cells);
        return savedAlloy * Catalog.BasePrice(Material.Alloy) + savedCells * Catalog.BasePrice(Material.Cells);
    }

    private ActionResult StartRelicExperiment(StartRelicLab cmd)
    {
        var quote = QuoteRelicExperiment(cmd.Port, cmd.Hull);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var port = At(cmd.Port).Port!;
        port.Stock = port.Stock.Add(Material.Relics, -quote.Relics);
        RecordStockFlow(port, Material.Relics, StockPool.Depot, -quote.Relics);
        RecordEconomy(EconomyEntryKind.Services, cmd.Port, Banner.Freehold, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Relics, units: quote.Relics);
        Of(Banner.Freehold).Credits -= quote.Fee;
        PayCivic(EconomyEntryKind.Services, cmd.Port, Banner.Freehold, EconomyAccount.Faction, quote.Fee);
        Governance.OperationalData -= quote.Data;
        State.RelicLab = new RelicLabRun
        {
            Port = cmd.Port, Hull = cmd.Hull, Relics = quote.Relics, Fee = quote.Fee, Data = quote.Data,
            Started = State.Tick, Ready = State.Tick + RelicExperimentTicks
        };
        EmitFact(SettlementFactKind.ProjectChanged, $"relic-lab:{cmd.Hull}", $"relic-lab:{cmd.Hull}:{State.Tick}:start",
            actor: Banner.Freehold.ToString(), receiver: cmd.Port.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: quote.Relics, cost: quote.Fee, detail: $"relic_lab=started;exchange_bid={quote.ExchangeBid};savings={quote.ProjectedSavings}");
        return ActionResult.Accept($"{Catalog.Sector(cmd.Port).Name} lab reserved {quote.Relics} t assayed Relics for one " +
            $"{Catalog.Ship(cmd.Hull).Name} experimental run ({quote.Seconds}s). Exchange bid forgone {quote.ExchangeBid:N0} cr; " +
            $"projected material savings {quote.ProjectedSavings:N0} cr.");
    }

    private ActionResult CancelRelicExperiment(CancelRelicLab cmd)
    {
        if (State.RelicLab is not { } run || cmd.Port is { } requested && requested != run.Port)
            return ActionResult.Reject("Select the active relic laboratory order.");
        State.RelicLab = null;
        if (Valid(run.Port) && At(run.Port).Port is { Owner: Banner.Freehold } port)
        {
            port.Stock = port.Stock.Add(Material.Relics, run.Relics);
            RecordStockFlow(port, Material.Relics, StockPool.Depot, run.Relics);
            RecordEconomy(EconomyEntryKind.Services, run.Port, Banner.Freehold, EconomyAccount.Consumed, EconomyAccount.Depot,
                material: Material.Relics, units: run.Relics);
            return ActionResult.Accept($"Relic experiment cancelled. {run.Relics} t reserved Relics returned to the depot; " +
                $"the {run.Fee} cr and {run.Data} Operational Data already spent are not refunded.");
        }
        return ActionResult.Accept("Relic experiment cancelled; the port holding the lot is no longer available.");
    }

    internal void StepRelicLab()
    {
        if (State.RelicLab is not { } run) return;
        if (!Valid(run.Port) || At(run.Port).Port is not { Owner: Banner.Freehold, Integrity: > 0 }) return;
        if (!Supplied(run.Port))
        {
            var nextReady = State.Tick + TicksPerSecond;
            if (nextReady > run.Ready) run.Ready = nextReady;
            return;
        }
        if (State.Tick < run.Ready) return;
        State.RelicLab = null;
        GrantBlueprint(run.Hull, isOriginal: false, runs: 1);
        EmitFact(SettlementFactKind.DiscoveryVerified, $"relic-blueprint:{run.Hull}",
            $"relic-blueprint:{run.Hull}:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: run.Port.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1, cost: run.Fee,
            detail: $"relic_lab=complete;hull={run.Hull};runs=1;relics={run.Relics}");
        Report($"{Catalog.Sector(run.Port).Name} lab completed a {Catalog.Ship(run.Hull).Name} experimental blueprint run.", NoticeKind.Trade);
    }

    private static bool ValidRelicLab(CampaignState state)
    {
        if (state.RelicLab is not { } run) return true;
        return Valid(run.Port) && Enum.IsDefined(run.Hull) && run.Relics == RelicExperimentLot &&
            run.Fee == RelicExperimentFee && run.Data == RelicExperimentData &&
            run.Started >= 0 && run.Started <= state.Tick && run.Ready >= run.Started &&
            run.Ready <= state.Tick + RelicExperimentTicks + RelicExperimentTicks;
    }
}
