using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawCargoGear(Ship ship)
    {
        var gear = Draft.CargoGear;
        var deliveries = mockup.Hull == ship.Hull ? ship.Deliveries : 0;
        var y = 359;
        void Select(string title, string value, CargoSystems next, string effect)
        {
            Label(title, 62, y + 10);
            Button(new(218, y, 195, 36), value.ToUpperInvariant(), () => Draft = Draft with { CargoGear = next });
            DrawTrimmed(effect, 434, y + 10, 532, 15, Ink.Text);
            y += 43;
        }
        Select("BAFFLE", gear.Gate.ToString(), gear with { Gate = NextEnum(gear.Gate) }, gear.Gate switch
        {
            Baffle.Fines => "48 u for up to 2 t at 90 u/s or less · 14 u otherwise",
            Baffle.Bulk => "40 u above 2 t or 90 u/s · 16 u otherwise",
            _ => "26 u capture radius at any closing speed"
        });
        Select("PRIORITY", Campaign.MaterialName(gear.Priority), gear with { Priority = NextEnum(gear.Priority) },
            "Reserved intake · pod cargo · collector preference");
        Select("PARTITION", gear.Reserve.ToString(), gear with { Reserve = NextEnum(gear.Reserve) },
            $"Protect {gear.Protected(mockup.Capacity)} of {mockup.Capacity} t during loose pickup only");
        Select("LAUNCH [G]", gear.Bay.ToString(), gear with { Bay = NextEnum(gear.Bay) }, gear.Bay switch
        {
            LaunchBay.Pod => "Up to 12 t to local Freehold depot · 2 fuel",
            LaunchBay.Collector => gear.Fuel == TankReserve.Lean ? "Fetch 4 t within 330 u · 1 fuel" : "Fetch 8 t within 620 u · 2 fuel",
            _ => "Fit a depot pod or a debris collector"
        });
        Select("FUEL FLOOR", gear.Fuel.ToString(), gear with { Fuel = NextEnum(gear.Fuel) },
            $"Keep {gear.FuelFloor()} fuel aboard · lean limits collector range");
        Select("PROSPECTING", gear.Search.ToString(), gear with { Search = NextEnum(gear.Search) },
            $"Nearby search · {gear.SearchHops(deliveries)} hops · veteran needs 3 trips ({deliveries} logged)");
        Label($"LAUNCH BAY   /   {gear.Price()} CR   ·   {gear.Mass()} T   ·   {gear.Draw()} POWER", 62, 635, Ink.Amber);
        Label("G launches in flight. Stay in sector to meet your collector.", 62, 680);
        Button(new(737, 664, 228, 39), "BACK TO PARTS", () => cargoPage = false);
    }
}
