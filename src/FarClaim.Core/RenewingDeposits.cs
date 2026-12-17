using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class Sector
{
    // Seconds the charted belt has stayed stripped below its renewal threshold.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DepletedSeconds { get; set; }
}

// Research note 04: deposits may renew, but a renewal must be a visible discovery
// and enter the ledger as a resource source rather than appear silently.
public sealed partial class Campaign
{
    public const float SeamRenewalDepletion = 0.6f;
    public const int SeamRenewalSeconds = 600;
    public const int RenewedSeamGrade = 3;
    public const int RenewedSeamRadius = 34;
    public const int RenewedSeamUnits = 36;

    public float BeltDepletion(SectorId at) => Valid(at) ? CampaignCoreBeltDepletion(At(at)) : 0f;

    private void StepRenewingDeposits()
    {
        foreach (var sector in State.Sectors)
        {
            if (!Charted(sector.Id) || CampaignCoreBeltDepletion(sector) < SeamRenewalDepletion)
            {
                sector.DepletedSeconds = 0;
                continue;
            }
            if (sector.DepletedSeconds < SeamRenewalSeconds) sector.DepletedSeconds++;
            if (sector.DepletedSeconds == SeamRenewalSeconds && RenewSeam(sector)) sector.DepletedSeconds = 0;
        }
    }

    // A full field of spent fragments would otherwise block renewal forever, so the
    // new seam forms around the smallest unclaimed fragment and keeps its tonnage.
    private bool RenewSeam(Sector sector)
    {
        Rock? absorbed = null;
        if (sector.Rocks.Count >= MaximumRocks - (sector.Lift?.Pieces ?? 0))
        {
            absorbed = sector.Rocks
                .Where(rock => !rock.Priority && !rock.Bored && !rock.Lunar && rock.AnchorCell is null &&
                    State.PulseTarget != rock.Id && sector.Deposit?.Anchor != rock.Id)
                .OrderBy(rock => rock.Units).ThenBy(rock => rock.Id.Value).FirstOrDefault();
            if (absorbed is null) return false;
            sector.Rocks.Remove(absorbed);
        }
        var spec = Catalog.Sector(sector.Id);
        var units = Math.Max(1, (int)MathF.Round(RenewedSeamUnits * (State.Config?.AsteroidRichness ?? 1f)));
        var position = FindRockPosition(sector, RenewedSeamRadius, Radius * 0.4f, Radius - 200f, generated: true);
        var rock = new Rock
        {
            Id = new(State.NextRock++),
            Position = position,
            Radius = RenewedSeamRadius,
            Grade = RenewedSeamGrade,
            Material = spec.Ore,
            TraceRemaining = spec.Ore == spec.Trace ? 0 : RenewedSeamGrade,
            Units = units + (absorbed?.Units ?? 0),
            Scanned = true
        };
        sector.Rocks.Add(rock);
        RecordEconomy(EconomyEntryKind.SeamRenewal, sector.Id, Banner.Freehold, EconomyAccount.Natural,
            EconomyAccount.Belt, material: rock.Material, units: units);
        Report($"{spec.Name} · survey finds a renewed {MaterialName(rock.Material)} seam in the stripped belt (+{units} t).", NoticeKind.Scan);
        if (Find(State.Flagship) is { } flagship && flagship.Sector == sector.Id)
            Emit(NoticeKind.Scan, SafeNormalize(position) * (Radius - 40f), position, Banner.Freehold, rock.Material);
        return true;
    }

    private static bool ValidRenewingDeposits(CampaignState state) =>
        state.Sectors.All(sector => sector is null || sector.DepletedSeconds is >= 0 and <= SeamRenewalSeconds);
}
