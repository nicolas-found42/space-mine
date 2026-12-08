using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int PromoTotalFrames = 660;
    private const int PromoSeed = 41702;
    private int promoStep;

    private void DrawHudChrome()
    {
        var hideCockpit = promoProbe && promoStep >= 598;
        if (deck == Deck.Cockpit)
        {
            if (!hideCockpit) DrawCockpit();
        }
        else DrawDeck();
        if (deck != Deck.Recovery && !promoProbe) DrawTop();
        if (!hideCockpit) DrawToast();
        if (clampLeft > 0 && (deck == Deck.Cockpit || clamping && deck == Deck.Station)) DrawBerthClamps();
        if (promoProbe) DrawPromoOverlay();
    }

    private void RunPromoFrame()
    {
        try
        {
            if (captureNext is not null) return;
            if (promoStep >= PromoTotalFrames)
            {
                Console.WriteLine($"Promo capture complete: {PromoTotalFrames} frames at 1440x900 (30 fps = {PromoTotalFrames / 30.0:0.0}s).");
                Exit();
                return;
            }

            switch (promoStep)
            {
                case 0:
                    SetupPromoScene1Mining();
                    break;
                case 105:
                    SetupPromoScene2Atlas();
                    break;
                case 195:
                    SetupPromoScene3Battle();
                    break;
                case 375:
                    SetupPromoScene4Command();
                    break;
                case 495:
                    SetupPromoScene5BiomeSweep(new SectorId(1)); // Glass Orchard
                    break;
                case 550:
                    SetupPromoScene5BiomeSweep(new SectorId(2)); // Rime Cut
                    break;
                case 605:
                    SetupPromoScene5BiomeSweep(new SectorId(4)); // Morrow Sound
                    break;
            }

            // Advance live simulation by 2 ticks (1/30s) per captured frame.
            if (promoStep < 105)
            {
                var input = PromoMiningInput(promoStep);
                RunTicks(Campaign.StepTime, input);
                RunTicks(Campaign.StepTime, input);
            }
            else if (promoStep is >= 105 and < 195)
            {
                if (promoStep == 135) ChooseAtlasLayer(ChartLayer.Routes);
                if (promoStep == 165) { ChooseAtlasLayer(ChartLayer.Markets); atlasLens = AtlasLens.OreRichness; }
                RunTicks(Campaign.StepTime, default);
                RunTicks(Campaign.StepTime, default);
            }
            else if (promoStep is >= 195 and < 375)
            {
                zoom = desiredZoom = 1.24f;
                // Keep promo camera flagship alive so Distress Tug recovery never interrupts the battle showcase.
                campaign.Flagship.HitPoints = campaign.Flagship.MaximumHull;
                campaign.Flagship.Shield = Math.Max(campaign.Flagship.Shield, campaign.Flagship.MaximumShield * 0.45f);
                RunTicks(Campaign.StepTime, new(0.18f, 0.30f, false, false, false, true));
                RunTicks(Campaign.StepTime, new(0.18f, 0.30f, false, false, false, true));
                campaign.Flagship.HitPoints = campaign.Flagship.MaximumHull;
            }
            else if (promoStep is >= 375 and < 495)
            {
                var rel = promoStep - 375;
                if (rel == 0) commandTab = CommandTab.Tactics;
                else if (rel == 24) commandTab = CommandTab.HubsOfficers;
                else if (rel == 48) commandTab = CommandTab.ExploreIntel;
                else if (rel == 72) commandTab = CommandTab.DiplomacyMarket;
                else if (rel == 96) commandTab = CommandTab.EndgameGalaxy;
                RunTicks(Campaign.StepTime, default);
                RunTicks(Campaign.StepTime, default);
            }
            else
            {
                zoom = desiredZoom = 1.06f;
                var cruise = new FlightInput(0.06f, 0.85f, false, false, false, false);
                RunTicks(Campaign.StepTime, cruise);
                RunTicks(Campaign.StepTime, cruise);
            }

            captureNext = $"frame_{promoStep:0000}";
            promoStep++;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            ProbeExitCode = 1;
            Exit();
        }
    }

    private void DrawPromoOverlay()
    {
        if (!promoProbe) return;
        var f = Math.Max(0, promoStep - 1);

        // Top cinematic ribbon (y=0..84) replaces top nav cleanly with zero overlap over deck headings or Outliner.
        if (f < 105)
            DrawPromoBanner("SURVEY THE BELT. CUT THE SEAM.", "2D NEWTONIAN FLIGHT  ·  PRECISION TRACE MINING", PromoAlpha(f, 0, 104));
        else if (f < 195)
            DrawPromoBanner("BUILD A LIVING LOGISTICS CORRIDOR", "AUTOMATED FLEETS  ·  SUPPLY FORECASTS  ·  ATLAS LENSES", PromoAlpha(f, 105, 194));
        else if (f < 375)
            DrawPromoBanner("250-SHIP CAPITAL FLEET WARFARE", "CLOSE-QUARTERS BALLISTICS  ·  EWAR  ·  SHIELDS & ABLATIVE ARMOR", PromoAlpha(f, 195, 374));
        else if (f < 495)
            DrawPromoBanner("DEEP EMPIRE COMMAND & DOCTRINES", "SQUADRONS  ·  OFFICERS  ·  RELICS  ·  MEGASTRUCTURES  ·  CRISES", PromoAlpha(f, 375, 494));
        else if (f < 598)
            DrawPromoBanner("FIVE PROCEDURAL FRONTIER BIOMES", "CLAIM SECTORS  ·  FORGE TREATIES  ·  FOUR VICTORY CHARTERS", PromoAlpha(f, 495, 597));
        else
        {
            // Full-screen cinematic FAR CLAIM end-card over pure unobstructed Morrow Sound space vista.
            var a = Math.Clamp((f - 598) / 14f, 0f, 1f);
            draw.Box(new(0, 0, Width, Height), Ink.Alpha(new Color(5, 9, 18), (int)(186 * a)));
            Glyph(Banner.Freehold, new(Width / 2f, Height / 2f - 122), 36, Ink.Alpha(Ink.Amber, (int)(255 * a)));
            var titleWidth = draw.Display.Measure("FAR CLAIM", 116);
            draw.Head("FAR CLAIM", (Width - titleWidth) / 2f, Height / 2f - 62, 116, Ink.Alpha(Ink.Text, (int)(255 * a)));
            draw.Rect(Width / 2 - 270, Height / 2 + 58, 540, 2, Ink.Alpha(Ink.Amber, (int)(235 * a)));
            draw.Center("MINE  ·  HAUL  ·  COMMAND  ·  CONQUER", new(Width / 2f, Height / 2f + 82), 22, Ink.Alpha(Ink.Amber, (int)(255 * a)));
            draw.Center("ORIGINAL 2D SPACE MINING & EMPIRE-BUILDING SIMULATION", new(Width / 2f, Height / 2f + 118), 14, Ink.Alpha(Ink.Dim, (int)(235 * a)));
        }
    }

    private static float PromoAlpha(int frame, int start, int end)
    {
        const float fade = 7f;
        var inA = Math.Clamp((frame - start + 2) / fade, 0f, 1f);
        var outA = Math.Clamp((end - frame + 2) / fade, 0f, 1f);
        return Math.Min(inA, outA);
    }

    private void DrawPromoBanner(string title, string subtitle, float alpha)
    {
        draw.Box(new(0, 0, Width, 84), new Color(7, 13, 23, 250));
        draw.Rect(0, 82, Width, 2, Ink.Alpha(Ink.Amber, (int)(235 * Math.Max(0.25f, alpha))));
        if (alpha <= 0.01f) return;
        Glyph(Banner.Freehold, new(44, 42), 14, Ink.Alpha(Ink.Amber, (int)(255 * alpha)));
        draw.Head(title, 76, 8, 42, Ink.Alpha(Ink.Text, (int)(255 * alpha)));
        draw.Text(subtitle, 78, 54, 15, Ink.Alpha(Ink.Amber, (int)(245 * alpha)));
        draw.Right("FAR CLAIM", Width - 42, 26, 24, Ink.Alpha(Ink.Dim, (int)(200 * alpha)));
    }

    private void SetupPromoScene1Mining()
    {
        campaign = Campaign.New(PromoSeed);
        captureLayer = CaptureLayer.Scene;
        atlasLens = AtlasLens.Standard;
        deck = Deck.Cockpit;
        zoom = desiredZoom = 1.12f;
        toastSeconds = 0;
        var ship = campaign.Flagship;
        ship.Docked = false;
        var rock = campaign.Local.Rocks.OrderBy(r => r.Position.LengthSquared()).First();
        var dir = Numerics.Normalize(rock.Position);
        ship.Position = rock.Position - dir * 210f;
        ship.Velocity = Numerics.Zero;
        ship.Heading = MathF.Atan2(dir.Y, dir.X);
        camera = new(ship.Position.X, ship.Position.Y);
    }

    private FlightInput PromoMiningInput(int step)
    {
        var ship = campaign.Flagship;
        var rock = campaign.Local.Rocks.OrderBy(r => Numerics.DistanceSquared(r.Position, ship.Position)).FirstOrDefault();
        var aim = rock is not null ? rock.Position : ship.Position + new Numerics(100, 0);
        if (rock is not null)
        {
            var d = rock.Position - ship.Position;
            if (d.LengthSquared() > 1f) ship.Heading = MathF.Atan2(d.Y, d.X);
        }
        return step switch
        {
            4 => new(0, 0, false, true, false, false, aim),
            >= 12 and < 44 => new(0, 0.9f, false, false, false, false, aim),
            >= 44 and < 56 => new(0, 0, true, false, false, false, aim),
            >= 56 and < 85 => new(0, 0, false, false, true, false, aim),
            _ => new(0, 0, false, false, true, false, aim, true)
        };
    }

    private void SetupPromoScene2Atlas()
    {
        campaign = Campaign.New(PromoSeed);
        var home = campaign.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 80, Cells: 60);
        campaign.Of(Banner.Freehold).Credits = 6400;
        foreach (var sid in new[] { 1, 2, 4, 6 })
        {
            var s = new SectorId(sid);
            campaign.At(s).Controller = Banner.Freehold;
            campaign.At(s).Port = new Port
            {
                Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot | Facilities.Exchange,
                Level = 2, Integrity = 280, SupplySeconds = 26, Stock = new Load(Ore: 40, Alloy: 20, Cells: 18)
            };
        }
        for (var i = 0; i < 6; i++)
        {
            var dst = new SectorId(i % 2 == 0 ? 1 : 4);
            campaign.State.Ships.Add(new Ship
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = i % 2 == 0 ? Hull.Hauler : Hull.Miner,
                Name = $"Convoy {i + 1}", Sector = Catalog.Home, Next = dst, Fit = Catalog.DefaultFit(Hull.Hauler),
                HitPoints = 180, Shield = 40, Crew = 2, Order = new(Duty.Haul, Catalog.Home, dst, Material.Cells), TransitSeconds = 4
            });
        }
        selectedSector = Catalog.Home;
        atlasLens = AtlasLens.Standard;
        ChooseAtlasLayer(ChartLayer.Claims);
        Navigate(Deck.Atlas);
        toastSeconds = 0;
    }

    private void SetupPromoScene3Battle()
    {
        campaign = Campaign.New(PromoSeed);
        captureLayer = CaptureLayer.Scene;
        atlasLens = AtlasLens.Standard;
        deck = Deck.Cockpit;
        toastSeconds = 0;

        // Place flagship in a Capital hull at center of a close-quarters multi-faction fleet battle.
        var flagship = campaign.Flagship;
        flagship.Hull = Hull.Capital;
        flagship.Fit = Catalog.DefaultFit(Hull.Capital).With(Slot.Gun, Module.ArcLance).With(Slot.Shield, Module.Bulwark);
        flagship.HitPoints = flagship.MaximumHull;
        flagship.Shield = flagship.MaximumShield;
        flagship.Docked = false;
        flagship.Position = new(0, 40);
        flagship.Velocity = Numerics.Zero;
        flagship.Heading = -0.35f;

        // Declare War across all banners so every faction exchanges live volleys.
        foreach (var rel in campaign.State.Diplomacy)
            rel.Status = Relation.War;

        var hulls = new[] { Hull.Capital, Hull.Frigate, Hull.Escort, Hull.Frigate };
        var guns = new[] { Module.ArcLance, Module.Coilgun, Module.Scattergun };
        for (var i = 0; i < 36; i++)
        {
            var angle = i * (MathF.Tau / 36f);
            var ring = 145f + (i % 3) * 115f;
            var banner = (Banner)(i % 4);
            var hull = hulls[i % hulls.Length];
            var fit = Catalog.DefaultFit(hull).With(Slot.Gun, guns[i % guns.Length]).With(Slot.Shield, Module.Bulwark);
            var pos = new Numerics(MathF.Cos(angle) * ring, MathF.Sin(angle) * ring);
            var inward = MathF.Atan2(-pos.Y, -pos.X);
            campaign.State.Ships.Add(new Ship
            {
                Id = new(campaign.State.NextShip++),
                Banner = banner,
                Hull = hull,
                Name = $"{banner} {i + 1}",
                Sector = Catalog.Home,
                Next = Catalog.Home,
                Fit = fit,
                Position = pos,
                Heading = inward,
                HitPoints = Catalog.Ship(hull).HullPoints,
                Shield = Catalog.Part(fit.Shield).Rating,
                Crew = Catalog.Ship(hull).Crew,
                Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
            });
        }

        zoom = desiredZoom = 1.24f;
        camera = new(0, 40);
    }

    private void SetupPromoScene4Command()
    {
        campaign = Campaign.New(PromoSeed);
        var home = campaign.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 200, Cells: 120);
        campaign.Of(Banner.Freehold).Credits = 9500;
        campaign.AwardOperationalData(350);
        campaign.Governance.CharterAuthority = 80;
        campaign.Execute(new SetAutoResumeWithdrawals(true));
        campaign.Execute(new CreateSquadron("Vanguard Wing", Catalog.Home, new Order(Duty.Patrol, Catalog.Home, Catalog.Home), Hull.Escort, 3));
        campaign.Execute(new ToggleOverheat(campaign.Flagship.Id, Slot.Gun));
        campaign.Execute(new BuyRepairPaste(campaign.Flagship.Id, 3));
        campaign.Execute(new RecruitOfficer("Capt. Vance", OfficerRole.Captain, OfficerTrait.PrecisionCutter));
        campaign.Execute(new RecruitOfficer("Chief Orlov", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist));
        campaign.Execute(new UnlockDoctrineRank(DoctrineBranch.Extraction));
        campaign.Execute(new LaunchScanProbe(Catalog.Home));
        campaign.Execute(new TriggerCrisis(CrisisKind.FluxStorm, Catalog.Neighbors(Catalog.Home)[0]));
        campaign.Execute(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, Catalog.Home));
        campaign.Execute(new DropBookmark(Catalog.Home, "Rich Seam Alpha", new(320, -140)));
        selectedSector = Catalog.Home;
        selectedShip = campaign.Flagship.Id;
        Navigate(Deck.Command);
        toastSeconds = 0;
    }

    private void SetupPromoScene5BiomeSweep(SectorId sector)
    {
        // Fresh clean Campaign prevents stale Crisis/Overheat alerts or Outliner boxes from Scene 4.
        campaign = Campaign.New(PromoSeed);
        captureLayer = CaptureLayer.Scene;
        atlasLens = AtlasLens.Standard;
        deck = Deck.Cockpit;
        toastSeconds = 0;
        var ship = campaign.Flagship;
        ship.Sector = ship.Next = sector;
        ship.Docked = false;
        ship.Position = new(-340, 110);
        ship.Velocity = new(145, -35);
        ship.Heading = -0.24f;
        zoom = desiredZoom = 1.06f;
        camera = new(ship.Position.X, ship.Position.Y);
    }
}
