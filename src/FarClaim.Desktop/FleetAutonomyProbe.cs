using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private ShipId probeAutonomyHauler;
    private ShipId probeAutonomyMiner;

    private void FleetAutonomyProbe(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 60:
                campaign = Campaign.New();
                var home = Catalog.Home;
                var destination = Catalog.Neighbors(home)[0];
                campaign.At(home).Port!.Stock = new Load(Ore: 42, Cells: 22);
                campaign.At(destination).Port = new Port
                {
                    Owner = Banner.Freehold, Facilities = Facilities.Exchange | Facilities.Depot,
                    Level = 1, Funds = 4500, Integrity = 170
                };
                probeAutonomyHauler = Add(Hull.Hauler).Id;
                probeAutonomyMiner = Add(Hull.Miner).Id;
                Navigate(Deck.Fleet);
                fleetAux = FleetAux.None;
                fleetFilter = FleetFilter.All;
                SelectShip(campaign.Find(probeAutonomyHauler)!);
                orderEnd = destination;
                break;
            case 61:
                click("REPEAT ORDER");
                break;
            case 62:
                click("LESS");
                break;
            case 63:
                if (draftOrderMode != OrderMode.DeliverOnce || draftOrderTons != 9 ||
                    campaign.Find(probeAutonomyHauler)?.Order.Duty != Duty.Standby)
                    throw new InvalidOperationException("Deliver once controls changed live state before transmission.");
                captureNext = "150-deliver-once-draft";
                break;
            case 64:
                click("TRANSMIT ORDER");
                break;
            case 65:
                if (campaign.Find(probeAutonomyHauler)?.Order.Autonomy != new OrderAutonomy(OrderMode.DeliverOnce, 9))
                    throw new InvalidOperationException("Deliver once did not transmit the selected physical quantity.");
                click("DELIVER ONCE");
                break;
            case 66:
                captureNext = "151-sell-reserve-draft";
                break;
            case 67:
                click("TRANSMIT ORDER");
                break;
            case 68:
                if (campaign.Find(probeAutonomyHauler)?.Order is not { Autonomy.Mode: OrderMode.SellAboveReserve,
                        Autonomy.Tons: 10, SettleAtExchange: true, Material: Material.Ore })
                    throw new InvalidOperationException("The Fleet sale did not transmit an ore reserve and market settlement.");
                SelectShip(campaign.Find(probeAutonomyMiner)!);
                break;
            case 69:
                click("REPEAT ORDER");
                break;
            case 70:
                captureNext = "152-mine-until-full-draft";
                break;
            case 71:
                click("TRANSMIT ORDER");
                break;
            case 72:
                if (campaign.Find(probeAutonomyMiner)?.Order is not { Autonomy.Mode: OrderMode.MineUntilFull,
                        Duty: Duty.Mine, SettleAtExchange: false })
                    throw new InvalidOperationException("The hold-at-belt mode was not transmitted from the Fleet draft.");
                Console.WriteLine("Fleet autonomy controls passed: Deliver Once, Sell Above Reserve, Mine Until Full.");
                Exit();
                break;
        }

        Ship Add(Hull hull)
        {
            var ship = new Ship
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = $"Probe {hull}",
                Hull = hull, Fit = Catalog.DefaultFit(hull), Sector = Catalog.Home, Next = Catalog.Home,
                Order = Order.StandbyAt(Catalog.Home)
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            ship.Crew = ship.RequiredCrew;
            campaign.State.Ships.Add(ship);
            return ship;
        }
    }
}
