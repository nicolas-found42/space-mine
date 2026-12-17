using FarClaim.Core;

namespace FarClaim.Desktop;

// Research 04 civic accounts: the station ledger names the sector's civic fund,
// its balance and where its money came from and went, largest flows first.
internal sealed partial class FarClaimGame
{
    private void DrawCivicAccount(SectorId at, int y)
    {
        var account = campaign.CivicAccountOf(at);
        draw.Card(new(1035, y, 346, 74), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        DrawTrimmed(account.Name.ToUpperInvariant(), 1047, y + 7, 210, 13, Ink.Text);
        draw.Right($"{account.Balance:N0} CR", 1371, y + 6, 15, Ink.Amber);
        DrawTrimmed(CivicFlowSummary("IN", account.TotalReceived, account.Sources), 1047, y + 30, 326, 12,
            account.TotalReceived > 0 ? Ink.Mint : Ink.Dim);
        DrawTrimmed(CivicFlowSummary("PAID", account.TotalPaid, account.Uses), 1047, y + 50, 326, 12,
            account.TotalPaid > 0 ? Ink.Text : Ink.Dim);
    }

    private static string CivicFlowSummary(string heading, long total, IReadOnlyList<CivicFlowLine> lines) =>
        lines.Count == 0 ? $"{heading} · NOTHING RECORDED YET" :
            $"{heading} {total:N0} CR · " + string.Join(" · ", lines.Take(2).Select(line =>
                $"{CivicShortLabel(line.Kind)} {line.Credits:N0}"));

    private static string CivicShortLabel(EconomyEntryKind kind) => kind switch
    {
        EconomyEntryKind.CrewPay => "WAGES",
        EconomyEntryKind.StationUpkeep => "UPKEEP",
        EconomyEntryKind.Services => "FEES",
        EconomyEntryKind.CivilianDemand => "CIVILIAN BUYS",
        EconomyEntryKind.CharterReward => "CHARTERS",
        _ => kind.ToString().ToUpperInvariant()
    };
}
