using System.Text;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class DataModScenarios
{
    private const string Json = """
        {"Version":1,"Id":"long-haul",
         "Modules":[{"Slot":"Hold","Name":"Light frame","Price":110,"Mass":7,"Draw":0,"Heat":0,"Rating":12,"Effect":"Adds 12 t of cargo"}],
         "Hulls":[{"Hull":"Rig","Name":"Swift rig","Price":390,"HullPoints":120,"Cargo":24}],
         "Prices":{"Ore":18}}
        """;
    private static DataPack Read(string json) => DataPack.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    public static void Run()
    {
        foreach (var invalid in new[] { Json.Replace("110", "-1"), Json.Replace("Rig", "Missing"),
            Json.Replace("18", "0"), Json.Replace("Hold", "Gun"), Json.Replace("long-haul", "../bogus"), "{}" })
        {
            try { Read(invalid); throw new InvalidOperationException("Accepted invalid data mod."); }
            catch (InvalidDataException) { }
        }

        var folder = Directory.CreateTempSubdirectory("farclaim-mod-");
        var path = Path.Combine(folder.FullName, "campaign.json");
        var ordinary = Campaign.New(41702).Serialize();
        try
        {
            Catalog.SetDataPack(Read(Json));
            Check.That(Catalog.Ship(Hull.Rig).Name == "Swift rig" && Catalog.BasePrice(Material.Ore) == 18,
                "The mod did not reach the yard and market.");
            var game = Campaign.New(41702);
            Check.Park(game, Catalog.Home);
            var hold = Catalog.ModulesForSlot(Slot.Hold)[^1];
            Check.That(Catalog.Part(hold).Name == "Light frame", "New hold missing from refit options.");
            Check.Give(game, new Equip(game.Flagship.Id, hold));
            var code = new Blueprint(1, "Custom", game.Flagship.Hull, game.Flagship.Fit, default, default).ShareCode();
            Check.That(Blueprint.Import(code).Fit.Hold == hold, "Modded blueprint lost the selected module.");
            game.Save(path);
            Check.That(Campaign.Open(path).Campaign.Flagship.Fit.Hold == hold, "Saved hold lost its ID.");
            try { Campaign.Deserialize(ordinary); throw new InvalidOperationException("Adopted unmodified save."); }
            catch (DataPackMismatchException) { }
            foreach (var mod in new DataPack?[] { Read(Json.Replace("110", "115")), null })
            {
                Catalog.SetDataPack(mod);
                try { Blueprint.Import(code); throw new InvalidOperationException("Accepted a mismatched module."); }
                catch (InvalidDataException) { }
                try { Campaign.Open(path); throw new InvalidOperationException("Loaded without matching data mod."); }
                catch (DataPackMismatchException e) when (e.Message.Contains("long-haul")) { }
                try { Campaign.New(41702).Save(path); throw new InvalidOperationException("Overwrote incompatible slot."); }
                catch (DataPackMismatchException) { }
            }
            Catalog.SetDataPack(Read(Json));
            Check.That(Campaign.Open(path).Campaign.Digest() == game.Digest(), "Restoring mod did not recover state.");
        }
        finally
        {
            Catalog.SetDataPack(null);
            folder.Delete(true);
        }
    }
}
