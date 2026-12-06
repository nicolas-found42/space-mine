using System.Diagnostics;
using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private ReplayRecording? replay;
    private int segmentIndex;
    private int ticksRemaining;
    private int markerWarmup;
    private string? marker;
    private bool entry;
    private bool confirmedHelmHit;
    private int openingClick;
    private int openingActions;
    private bool sortieTargetPresented;
    private readonly List<double> renderSamples = new(3600);

    private void RunProbeFrame()
    {
        try
        {
            if (driveProbe) PlayProbe();
            else CaptureProbe();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            ProbeExitCode = 1;
            Exit();
        }
    }

    private void CaptureProbe()
    {
        switch (++probeFrame)
        {
            case 4: captureNext = "01-cockpit"; break;
            case 9: ProbeClick(494, 41); break;
            case 30: captureNext = "02-atlas"; break;
            case 32: ProbeClick(1334, 160); break;
            case 36: captureNext = "03-markets"; break;
            case 40: ProbeClick(869, 42); break;
            case 61: captureNext = "04-charters"; break;
            case 63:
                PrintRenderSamples();
                renderSamples.Clear();
                PrepareStressView();
                break;
            case 75: captureNext = "05-tactical-battle"; break;
            case 175:
                PrintRenderSamples();
                PrintFlightLayout();
                Exit();
                break;
        }
        if (probeFrame > 63)
        {
            if (probeFrame % 15 == 0)
            {
                for (var i = 0; i < 67; i++)
                {
                    var point = new Numerics((i % 12 - 6) * 97, (i / 12 - 2) * 94);
                    effects.Receive(new(NoticeKind.Break, point, default, (Banner)(i % 4), Material.Alloy), false);
                }
            }
            RunTicks(Campaign.StepTime, new(0, 0, true, false, false, false));
        }
    }

    private void PrepareStressView()
    {
        campaign = Campaign.New();
        var registry = campaign.State.Ships;
        var wing = new SectorId(0);
        for (var i = 0; i < 249; i++)
        {
            var position = new Numerics((i % 19 - 9) * 72, (i / 19 - 6) * 69 + 480);
            var banner = i % 2 == 0 ? Banner.Cinder : Banner.Vesper;
            var type = i % 4 == 0 ? Hull.Frigate : i % 7 == 0 ? Hull.Capital : Hull.Escort;
            var fitting = Catalog.DefaultFit(type);
            registry.Add(new()
            {
                Id = new(campaign.State.NextShip++), Banner = banner, Hull = type, Name = $"Stress contact {i}",
                Sector = wing, Next = wing, Fit = fitting, Position = position, Heading = i * .7f,
                HitPoints = Catalog.Ship(type).HullPoints, Shield = Catalog.Part(fitting.Shield).Rating,
                Crew = Catalog.Ship(type).Crew, Order = new(Duty.Patrol, wing, wing)
            });
        }
        campaign.Flagship.Position = new(30, 580);
        camera = X(campaign.Flagship.Position);
        desiredZoom = .66f;
        zoom = desiredZoom;
        Navigate(Deck.Cockpit);
        Console.WriteLine("Stress view starting with 250 active spacecraft and repeated 2,010-particle bursts.");
    }

    private void PlayProbe()
    {
        replay ??= ReplayRecording.Read(Path.Combine(probeDirectory!, "campaign.replay.json"));
        if (probeFrame++ == 0 && replay.Seed != campaign.State.Seed)
        {
            campaign = Campaign.New(replay.Seed);
            camera = X(campaign.Flagship.Position);
        }
        if (marker is not null)
        {
            if (markerWarmup > 0)
            {
                markerWarmup--;
                return;
            }
            if (openingProbe && marker == "01a-survey-return" && !sortieTargetPresented)
                throw new InvalidDataException("The first survey had no visible cutter target.");
            captureNext = marker;
            marker = null;
            return;
        }
        var budget = 120;
        while (budget > 0 && segmentIndex < replay.Segments.Length)
        {
            var segment = replay.Segments[segmentIndex];
            if (openingProbe && segment.Commands.Length != 0)
            {
                if (!entry)
                {
                    entry = true;
                    return;
                }
                ReplayOpeningAction(segment.Commands.Single());
                return;
            }
            if (!entry)
            {
                entry = true;
                ticksRemaining = segment.Ticks;
                foreach (var command in segment.Commands)
                {
                    if (!Apply(command).Ok)
                        throw new InvalidDataException($"Rendered replay diverged at {segmentIndex}: {command}");
                }
                if (segment.Capture is { } image)
                {
                    StageCapture(image);
                    segmentIndex++;
                    entry = false;
                    return;
                }
            }
            var step = Math.Min(budget, ticksRemaining);
            for (var i = 0; i < step; i++)
                campaign.Step(segment.Input);
            if (step != 0)
            {
                foreach (var signal in campaign.Signals)
                {
                    effects.Receive(signal, reducedMotion);
                    if (campaign.State.Progress.Won && signal.Kind == NoticeKind.Hit &&
                        signal.Source == campaign.Flagship.Id)
                        confirmedHelmHit = true;
                }
                campaign.ClearSignals();
            }
            budget -= step;
            ticksRemaining -= step;
            if (ticksRemaining != 0) continue;
            segmentIndex++;
            entry = false;
        }
        if (segmentIndex != replay.Segments.Length) return;
        var digest = campaign.Digest();
        if (digest != replay.FinalDigest)
            throw new InvalidDataException($"Expected {replay.FinalDigest}, replay produced {digest}.");
        if (openingProbe)
        {
            var progress = campaign.State.Progress;
            if (progress.Sold < Campaign.FirstSaleTons || progress.Refit == 0 || progress.Delivered < 18 || openingActions == 0)
                throw new InvalidDataException("The opening UI did not reach the first independent delivery.");
            Console.WriteLine($"Opening UI matched {digest} using {openingActions} visible actions. Sold {progress.Sold} t and crew delivered {progress.Delivered} t.");
        }
        else
        {
            if (!campaign.State.Progress.Won) throw new InvalidDataException("Replay did not complete the campaign.");
            Console.WriteLine($"Desktop replay matched {digest} after {campaign.State.Tick} ticks and won.");
        }
        PrintRenderSamples();
        PrintFlightLayout();
        Exit();
    }

    private void ReplayOpeningAction(Command command)
    {
        // Coordinates are in the same logical canvas used for live pointer hit testing.
        (int X, int Y)[] clicks = command switch
        {
            Dock => [(720, 676)],
            TradeHold => [(740, 41), (780, 161), (519, 753)],
            ClaimContract => [(871, 41), (195, 785)],
            Equip { Module: Module.Torch } => [(740, 41), (1300, 161), (878, 552)],
            Commission { Hull: Hull.Miner } => [(740, 41), (1120, 161), (874, 411)],
            Recruit => [(612, 41), (910, 697)],
            Assign => [(612, 41), (623, 697)],
            _ => throw new InvalidDataException($"Unexpected opening action {command}.")
        };
        var click = clicks[openingClick++];
        ProbeClick(click.X, click.Y);
        if (openingClick < clicks.Length) return;
        openingClick = 0;
        openingActions++;
        segmentIndex++;
        entry = false;
    }

    private void PrintFlightLayout()
    {
        Console.WriteLine($"Flight layout verified at {viewport.Width}×{viewport.Height} across {flightLayoutChecks} frames. " +
            $"Peak active non-player contacts {highestContactCount}. Dense mode rendered up to {mostDetailContacts} full hulls " +
            $"and {mostGroups} groups, with zero layout-bound or contact-overlap violations.");
    }

    private void StageCapture(string image)
    {
        if (image.StartsWith("19-helm-hit-", StringComparison.Ordinal) && !confirmedHelmHit)
            throw new InvalidDataException("Desktop replay reached the helm checkpoint without a confirmed flagship hit.");
        marker = image;
        markerWarmup = 13;
        selectedSector = campaign.Flagship.Sector;
        selectedShip = campaign.Flagship.Id;
        if (image.Contains("exchange") || image.Contains("market"))
        {
            service = ServicePage.Exchange;
            Navigate(Deck.Station);
        }
        else if (image.Contains("refit"))
        {
            service = ServicePage.Fittings;
            Navigate(Deck.Station);
        }
        else if (image.Contains("industry"))
        {
            service = ServicePage.Facilities;
            Navigate(Deck.Station);
        }
        else if (image.Contains("fleet") || image.Contains("chain"))
        {
            Navigate(Deck.Fleet);
            var ship = OwnedFleet().LastOrDefault();
            if (ship is not null) SelectShip(ship);
        }
        else if (image.Contains("claim") || image.Contains("war") || image.Contains("victory"))
        {
            var last = image.LastIndexOf('-');
            if (last >= 0 && int.TryParse(image[(last + 1)..], out var id) && Campaign.Valid(new(id))) selectedSector = new(id);
            layer = image.Contains("fleet") ? ChartLayer.Routes : ChartLayer.Claims;
            Navigate(Deck.Atlas);
        }
        else Navigate(Deck.Cockpit);
        deckBlend = 1;
        camera = X(campaign.Flagship.Position);
        toastSeconds = 0;
        Console.WriteLine($"Captured {image} at tick {campaign.State.Tick}.");
    }

    private void ProbeClick(int x, int y)
    {
        cursor = new(x, y);
        if (hotspots.LastOrDefault(target => target.Rect.Contains(cursor.ToPoint())) is not { Enabled: true } ||
            !ActivateAt(cursor))
            throw new InvalidOperationException($"No enabled {deck} control at {x},{y}.");
        cursor = cursorInitial;
    }

    private void PrintRenderSamples()
    {
        if (renderSamples.Count < 2) return;
        var sorted = renderSamples.Order().ToArray();
        Console.WriteLine($"Hidden DesktopGL render CPU {sorted.Length} frames p50={sorted[sorted.Length / 2]:F2} ms " +
            $"p95={sorted[(int)(sorted.Length * .95f)]:F2} ms p99={sorted[(int)(sorted.Length * .99f)]:F2} ms.");
    }

    private void SampleRender(long began)
    {
        if (probeDirectory is not null && probeFrame > 3 && captureNext is null)
            renderSamples.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
    }
}
