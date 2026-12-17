using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Frames after the fleet order probe: civic accounts in the station ledger.
    // The last frame exits.
    private void EconomyEndgameProbe(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 0:
            {
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                campaign.Of(Banner.Freehold).Credits = 2_000;
                var home = campaign.At(Catalog.Home).Port!;
                home.Level = 2;
                home.Stock = new(Alloy: 35, Cells: 35, Silica: 20);
                home.Processing.UpkeepSeconds = 118;
                if (!campaign.Execute(new RecruitOfficer("Ledger Clerk", OfficerRole.StationChief, OfficerTrait.Quartermaster)).Ok)
                    throw new InvalidOperationException("The probe could not pay an officer fee into the civic fund.");
                for (var tick = 0; tick < 3 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                var account = campaign.CivicAccountOf(Catalog.Home);
                if (!account.Sources.Any(line => line.Kind == EconomyEntryKind.StationUpkeep) ||
                    !account.Sources.Any(line => line.Kind == EconomyEntryKind.Services))
                    throw new InvalidOperationException("Upkeep and the officer fee did not reach the Home civic fund: " +
                        string.Join(", ", account.Sources.Select(line => $"{line.Label} {line.Credits}")));
                selectedSector = Catalog.Home;
                service = ServicePage.Exchange;
                exchangeLedgerOpen = true;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            }
            case 1:
                captureNext = "190-civic-account";
                Console.WriteLine("The Home civic fund received upkeep and an officer fee and the exchange ledger names both.");
                break;
            case 2:
            {
                exchangeLedgerOpen = false;
                var empty = campaign.State.Sectors.First(sector => sector.Port is null && sector.Id != Catalog.Home);
                var patrol = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Far picket",
                    Sector = empty.Id, Next = empty.Id, Fit = Catalog.Standard, Fuel = 12, Crew = Catalog.Ship(Hull.Escort).Crew,
                    Order = new(Duty.Patrol, empty.Id, empty.Id), Voyage = Voyage.Working,
                    StoresUsed = Campaign.FieldStoresCapacity - 1, StoresSeconds = Campaign.FieldStoresSecondsPerUnit - 2
                };
                patrol.HitPoints = patrol.MaximumHull;
                campaign.State.Ships.Add(patrol);
                for (var tick = 0; tick < 3 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (!campaign.ShortOfStores(patrol) || patrol.Order.Duty != Duty.Patrol)
                    throw new InvalidOperationException("The picket did not run short of stores while keeping its patrol.");
                SelectShip(patrol);
                toastSeconds = 0;
                Navigate(Deck.Fleet);
                break;
            }
            case 3:
                captureNext = "191-field-stores-short";
                Console.WriteLine("A picket out of field stores kept its patrol and the Fleet stat column named the shortfall.");
                break;
            default:
                Console.WriteLine("Economy and endgame probes passed.");
                Exit();
                break;
        }
    }
}
