using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly List<DataPack> dataMods = [];
    private string ModsFolder => Path.Combine(probeModRoot ?? Path.GetDirectoryName(Path.GetFullPath(saveFile))!, "Mods");
    private string? probeModRoot;
    private string SelectionFile => Path.Combine(ModsFolder, "enabled.txt");
    private string? nextMod;
    private string modNotice = "";
    private bool modMenu;
    private int modPage;

    private DataPack? ReadMods()
    {
        dataMods.Clear();
        modNotice = "";
        nextMod = null;
        if (!Directory.Exists(ModsFolder)) return null;
        try
        {
            if (File.Exists(SelectionFile) && new FileInfo(SelectionFile).Length <= 64)
                nextMod = File.ReadAllText(SelectionFile).Trim();
            var duplicate = new HashSet<string>();
            foreach (var path in Directory.EnumerateFiles(ModsFolder, "*.json").Order(StringComparer.Ordinal))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    var pack = DataPack.Read(stream);
                    if (dataMods.Any(other => other.Id == pack.Id)) duplicate.Add(pack.Id);
                    dataMods.Add(pack);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                { modNotice = $"Skipped {Path.GetFileName(path)}. {e.Message}"; }
            }
            if (dataMods.RemoveAll(pack => duplicate.Contains(pack.Id)) > 0)
                modNotice = "Duplicate mod IDs were skipped. Keep one file for each ID.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { modNotice = "Could not read Mods. Check folder permissions."; }
        var selected = dataMods.Find(pack => pack.Id == nextMod);
        if (selected == null && nextMod != null)
            modNotice = "Selected mod unavailable. Its save is untouched. Using the standard slot.";
        return selected;
    }

    private void ChooseMod(string? id)
    {
        try
        {
            if (id == null) File.Delete(SelectionFile);
            else File.WriteAllText(SelectionFile, id);
            nextMod = id;
            modNotice = "Restart Far Claim to use the selected save slot.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { modNotice = "Could not change Mods/enabled.txt. Check folder permissions."; }
    }

    private void DrawMods()
    {
        Surface(new(92, 111, 1256, 677), Cyan);
        draw.Head("Data mods", 140, 151, 48, Ink.Text);
        Label($"ACTIVE    /    {Catalog.ActivePack?.Id ?? "STANDARD"}", 143, 220, Cyan);
        Label("Place JSON files in Mods beside your save. Restart to switch slots.", 143, 256, Ink.Text);
        Control(new(1010, 158, 288, 48), "BACK", () => modMenu = false, glyph: Mark.Menu);
        Control(new(143, 311, 310, 47), "DISABLE MODS", () => ChooseMod(null), selected: nextMod == null);
        Label("Use the standard campaign on next launch.", 486, 326, Ink.Dim);
        var row = 0;
        foreach (var pack in dataMods.Skip(modPage * 4).Take(4))
        {
            var y = 378 + row++ * 65;
            Control(new(143, y, 310, 47), pack.Id, () => ChooseMod(pack.Id), selected: nextMod == pack.Id);
            Label($"{pack.Modules.Length} MODULES    {pack.Hulls.Length} HULLS    {pack.Prices.Count} PRICES" +
                (nextMod == pack.Id ? "    /    NEXT LAUNCH" : ""), 486, y + 14, Ink.Text);
        }
        if (dataMods.Count == 0) Label("No valid data mods found.", 143, 405, Ink.Dim);
        if (dataMods.Count > 4)
        {
            Control(new(143, 646, 180, 43), "PREVIOUS", () => modPage--, modPage > 0,
                disabledReason: modPage > 0 ? null : "FIRST MOD PAGE");
            Control(new(340, 646, 180, 43), "NEXT", () => modPage++, (modPage + 1) * 4 < dataMods.Count,
                disabledReason: (modPage + 1) * 4 < dataMods.Count ? null : "LAST MOD PAGE");
        }
        DrawTrimmed(modNotice.Length > 0 ? modNotice : ModsFolder, 143, 722, 1140, 16, Ink.Amber);
    }
}
