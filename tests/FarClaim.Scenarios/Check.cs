using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class Check
{
    public static void That(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    public static void Tick(Campaign game, int ticks, FlightInput input = default, Action<Signal>? observe = null)
    {
        for (var i = 0; i < ticks; i++)
        {
            game.Step(input);
            if (observe is not null)
                foreach (var signal in game.Signals) observe(signal);
            game.ClearSignals();
        }
    }

    public static void Give(Campaign game, Command command)
    {
        var result = game.Execute(command);
        That(result.Ok, $"{command}: {result.Message}");
        if (command is Commission commission) game.CompleteQueuedHullForSetup(commission.At);
    }

    public static long Money(Campaign game) =>
        (game.State.Opportunities?.Sum(opportunity => (long)opportunity.HeldCredits) ?? 0) +
        (game.State.ForeignCommissions?.Sum(commission => (long)commission.HeldCredits) ?? 0) +
        (game.State.Strategic?.FoundingProjects.Sum(project => (long)project.HeldCredits) ?? 0) +
        (game.State.Strategic?.PassageBonds.Values.Sum(bond => (long)bond.HeldCredits) ?? 0) +
        game.State.Factions.Sum(faction => (long)faction.Credits) +
        game.State.Sectors.Sum(sector => (long)sector.CivilianSpend + (sector.Port?.Funds ?? 0)) +
        game.State.Ships.Sum(ship => ship.Freight is { } contract ? (long)contract.Terms.Payout + contract.Terms.Collateral +
            (contract.Phase == FreightPhase.AwaitingPickup ? contract.Terms.Purchase : 0) : 0);

    public static void World(Campaign game)
    {
        foreach (var faction in game.State.Factions) That(faction.Credits >= 0, "Negative faction credits.");
        foreach (var sector in game.State.Sectors)
        {
            if (sector.Port is not { } port) continue;
            That(port.Funds >= 0 && port.Occupied <= port.Capacity && port.Integrity is > 0 &&
                port.Integrity <= port.MaximumIntegrity, $"Port bounds failed in {sector.Id}.");
            var inbound = Catalog.Materials.Sum(material => game.Inventory(sector.Id, material).Inbound);
            That(port.Occupied + inbound <= port.Capacity &&
                port.Stock.Total + game.ReservedCapacity(sector.Id, false) <= port.WarehouseCapacity &&
                port.MarketStock.Total + game.ReservedCapacity(sector.Id, true) <= port.MarketCapacity,
                $"Reservations exceed physical capacity in {sector.Id}.");
            That(game.Inventory(sector.Id, Material.Cells).ReservedFunds <= port.Funds, "Reservations exceed settlement funds.");
            foreach (var material in Catalog.Materials)
                That(port.Stock[material] >= 0 && port.MarketStock[material] >= 0, "Negative warehouse or public stock.");
        }
        foreach (var ship in game.State.Ships)
        {
            That(ship.Cargo.Total <= ship.Capacity && ship.Fuel is >= 0 and <= 24, "Invalid hold or fuel.");
            foreach (var material in Catalog.Materials) That(ship.Cargo[material] >= 0, "Negative cargo.");
        }
    }

    public static void Park(Campaign game, SectorId sector)
    {
        var ship = game.Flagship;
        ship.Sector = sector;
        ship.Next = sector;
        ship.Position = Vector2.UnitY * 105;
        ship.Velocity = Vector2.Zero;
        ship.Docked = false;
        Give(game, new Dock());
    }
}
