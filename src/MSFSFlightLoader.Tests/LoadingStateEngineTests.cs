using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSFlightLoader.Core.Estimation;
using MSFSFlightLoader.Core.Input;
using MSFSFlightLoader.Core.SimConnect;
using MSFSFlightLoader.Core.StateMachine;
using Xunit;

namespace MSFSFlightLoader.Tests;

public sealed class LoadingStateEngineTests
{
    [Fact]
    public void ProgressEstimator_IsStrictlyMonotonic_AndCapsAt98BeforeComplete()
    {
        var est = new ProgressEstimator();
        double prevPct = -1;
        int prevStage = -1;

        for (int sec = 0; sec <= 300; sec += 2)
        {
            var (pct, stage) = est.Evaluate(TimeSpan.FromSeconds(sec), LoadingStage.PrepareFlight, isComplete: false);
            Assert.True(pct >= prevPct - 1e-9, $"Progress regressed at {sec}s: {pct} < {prevPct}");
            Assert.True((int)stage >= prevStage, $"Stage regressed at {sec}s: {stage} < {prevStage}");
            Assert.True(pct <= ProgressEstimator.MaxPreCompletePercent + 1e-9);
            prevPct = pct;
            prevStage = (int)stage;
        }

        Assert.Equal(LoadingStage.InitializeCockpit, (LoadingStage)prevStage);
        Assert.InRange(prevPct, 96.0, 98.0);

        var (donePct, doneStage) = est.Evaluate(TimeSpan.FromSeconds(40), LoadingStage.InitializeCockpit, isComplete: true);
        Assert.Equal(100.0, donePct);
        Assert.Equal(LoadingStage.InitializeCockpit, doneStage);
    }

    [Fact]
    public void ProgressEstimator_AdaptsExpectedDurationUsingMedianOfHistory()
    {
        var est = new ProgressEstimator();
        Assert.False(est.ExpectedFromHistory);
        Assert.Equal(ProgressEstimator.DefaultExpectedDuration, est.ExpectedDuration);

        est.RecordCompletedDuration(TimeSpan.FromSeconds(20));
        est.RecordCompletedDuration(TimeSpan.FromSeconds(50));
        est.RecordCompletedDuration(TimeSpan.FromSeconds(30));

        Assert.True(est.ExpectedFromHistory);
        Assert.Equal(TimeSpan.FromSeconds(30), est.ExpectedDuration);

        // Outlier below 8s or above 300s is ignored
        est.RecordCompletedDuration(TimeSpan.FromSeconds(2));
        est.RecordCompletedDuration(TimeSpan.FromSeconds(500));
        Assert.Equal(TimeSpan.FromSeconds(30), est.ExpectedDuration);
    }

    [Fact]
    public void BootAndMenuAircraftPreview_NeverTriggersLoading()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:44:53Z");

        // Boot sequence: Cam 0 -> 11 -> 32 -> 35 -> 12
        engine.OnSystemEvent(ProbeSystemEventId.Sim, 1, t0);
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(1), cam: 0, simTime: 0, lat: 0, lon: 90, title: "A350"));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(2), cam: 11, simTime: 0.2, lat: 0, lon: 90, title: "A350"));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(3), cam: 32, simTime: 1.1, lat: 0, lon: 90, title: "A350"));
        engine.OnFilenameEvent(ProbeSystemEventId.AircraftLoaded, @"...\a350\aircraft.cfg", t0.AddSeconds(4));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(5), cam: 35, simTime: 1.8, lat: 0, lon: 90, title: "A350"));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(6), cam: 12, simTime: 1.8, lat: 0, lon: 90, title: "A350"));

        // Aircraft preview swap on World Map (Cam=12)
        engine.OnFlowEvent(SimConnectFlowEvent.TeleportStart, "", t0.AddSeconds(7));
        engine.OnFlowEvent(SimConnectFlowEvent.TeleportDone, "", t0.AddSeconds(7));
        engine.OnFilenameEvent(ProbeSystemEventId.AircraftLoaded, @"...\a20n\aircraft.cfg", t0.AddSeconds(8));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(9), cam: 12, simTime: 0.6, lat: 47.5, lon: -122.3, title: "A320neo"));

        var snap = engine.GetSnapshot(t0.AddSeconds(10));
        Assert.Equal(LoaderLifecycleState.Idle, snap.LifecycleState);
        Assert.False(snap.IsVisible);
    }

    [Fact]
    public void CtrlEnter_StartsPendingImmediately_AndCancelsOnTimeoutIfNoFlightLoads()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:45:00Z");

        // Must be on World Map (Cam=12)
        engine.OnTelemetry(MakeSnap(t0, cam: 12, simTime: 0, lat: 47.5, lon: -122.3, title: "A320neo"));

        engine.OnCtrlEnter(t0.AddSeconds(1));
        var active = engine.GetSnapshot(t0.AddSeconds(1.2));
        Assert.Equal(LoaderLifecycleState.PendingStart, active.LifecycleState);
        Assert.True(active.IsVisible);
        Assert.Equal(LoadingStage.PrepareFlight, active.CurrentStage);

        // No SimConnect FlightLoaded within 6s -> auto-cancels back to Idle
        engine.Tick(t0.AddSeconds(8));
        var cancelled = engine.GetSnapshot(t0.AddSeconds(8));
        Assert.Equal(LoaderLifecycleState.Idle, cancelled.LifecycleState);
        Assert.False(cancelled.IsVisible);
    }

    [Fact]
    public void DisconnectDuringLoading_ResetsCleanlyToIdle()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:45:00Z");

        engine.OnTelemetry(MakeSnap(t0, cam: 12, simTime: 0, lat: 47.5, lon: -122.3, title: "A320neo"));
        engine.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(1));
        Assert.Equal(LoaderLifecycleState.Loading, engine.LifecycleState);

        engine.OnDisconnected(t0.AddSeconds(5), "Simulator QUIT");
        Assert.Equal(LoaderLifecycleState.Idle, engine.LifecycleState);
        Assert.False(engine.GetSnapshot(t0.AddSeconds(5)).IsVisible);
    }

    [Fact]
    public void LiveCaptureReplay_VerifiesZeroBootFalseTrigger_BothFlights_Monotonicity_AndAutoHide()
    {
        string logPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "probe-20261223-203818.jsonl");

        Assert.True(File.Exists(logPath), $"Expected Step 2 live capture log at {logPath}");

        var engine = new LoadingStateEngine();
        var lines = File.ReadAllLines(logPath);

        int completedCount = 0;
        var completedStagesSeen = new List<LoadingStage>();
        double lastActivePercent = 0;
        bool wasActive = false;
        DateTimeOffset firstClickUtc = DateTimeOffset.Parse("2026-12-23T12:45:37.363Z");
        DateTimeOffset flight1CockpitUtc = DateTimeOffset.Parse("2026-12-23T12:46:18.172Z");
        DateTimeOffset? flight1CompletedUtc = null;
        DateTimeOffset? flight2CompletedUtc = null;

        DateTimeOffset prevUtc = DateTimeOffset.MinValue;
        var camRx = new Regex(@"Cam=(-?\d+), SimTime=([0-9.\-]+) \(adv=(True|False)\), Disabled=(True|False), Ground=(True|False), Lat=([0-9.\-]+), Lon=([0-9.\-]+), Title='([^']*)'");
        var clickRx = new Regex(@"Norm=\(([0-9.\-]+),([0-9.\-]+)\), Screen=\((-?\d+),(-?\d+)\), Win=(\d+)x(\d+)");
        var fileRx = new Regex(@"File='([^']*)'");
        var fltRx = new Regex(@"FltPath='([^']*)'");
        var dataRx = new Regex(@"Data=(\d+)");

        void StepTicksUntil(DateTimeOffset targetUtc)
        {
            if (prevUtc == DateTimeOffset.MinValue)
            {
                prevUtc = targetUtc;
                return;
            }
            var cur = prevUtc.AddMilliseconds(200);
            while (cur < targetUtc)
            {
                engine.Tick(cur);
                CheckSnapshot(cur);
                cur = cur.AddMilliseconds(200);
            }
            prevUtc = targetUtc;
        }

        void CheckSnapshot(DateTimeOffset nowUtc)
        {
            var snap = engine.GetSnapshot(nowUtc);

            // Must NEVER trigger before user's Start Flight click on World Map
            if (nowUtc < firstClickUtc)
            {
                Assert.Equal(LoaderLifecycleState.Idle, snap.LifecycleState);
                Assert.False(snap.IsVisible);
            }

            // Flight 1 must NOT hit 100% during Walkaround (Cam=30) before cockpit entry!
            if (nowUtc >= firstClickUtc && nowUtc < flight1CockpitUtc)
            {
                Assert.NotEqual(LoaderLifecycleState.CompletedHold, snap.LifecycleState);
                Assert.True(snap.EstimatedPercent <= ProgressEstimator.MaxPreCompletePercent);
            }

            if (snap.LifecycleState is LoaderLifecycleState.PendingStart or LoaderLifecycleState.Loading)
            {
                if (wasActive)
                {
                    Assert.True(snap.EstimatedPercent >= lastActivePercent - 1e-6,
                        $"Progress regressed at {nowUtc:HH:mm:ss.fff}: {snap.EstimatedPercent} < {lastActivePercent}");
                }
                wasActive = true;
                lastActivePercent = snap.EstimatedPercent;
                if (!completedStagesSeen.Contains(snap.CurrentStage))
                {
                    completedStagesSeen.Add(snap.CurrentStage);
                }
            }
            else if (snap.LifecycleState == LoaderLifecycleState.CompletedHold)
            {
                if (wasActive)
                {
                    completedCount++;
                    Assert.Equal(100.0, snap.EstimatedPercent);
                    Assert.All(snap.Stages, s => Assert.Equal(StageItemStatus.Completed, s.Status));
                    if (completedCount == 1) flight1CompletedUtc = nowUtc;
                    if (completedCount == 2) flight2CompletedUtc = nowUtc;
                }
                wasActive = false;
                lastActivePercent = 0;
            }
            else if (snap.LifecycleState == LoaderLifecycleState.Idle)
            {
                wasActive = false;
                lastActivePercent = 0;
            }
        }

        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            DateTimeOffset utc = root.GetProperty("utc").GetDateTimeOffset();
            string cat = root.GetProperty("category").GetString() ?? "";
            string name = root.GetProperty("name").GetString() ?? "";
            string details = root.GetProperty("details").GetString() ?? "";

            StepTicksUntil(utc);

            if (cat == "Input" && name == "LeftClick")
            {
                var m = clickRx.Match(details);
                if (m.Success)
                {
                    engine.OnForegroundLeftClick(new ForegroundClickInfo(
                        utc,
                        int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                        int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                        int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture),
                        int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture)));
                }
            }
            else if (cat == "Input" && name == "Ctrl+Enter")
            {
                engine.OnCtrlEnter(utc);
            }
            else if (cat == "SystemEvent")
            {
                var m = dataRx.Match(details);
                if (m.Success && Enum.TryParse<ProbeSystemEventId>(name, out var evId))
                {
                    engine.OnSystemEvent(evId, uint.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), utc);
                }
            }
            else if (cat == "SystemEventFilename")
            {
                var m = fileRx.Match(details);
                if (m.Success && Enum.TryParse<ProbeSystemEventId>(name, out var evId))
                {
                    engine.OnFilenameEvent(evId, m.Groups[1].Value, utc);
                }
            }
            else if (cat == "FlowEvent")
            {
                var m = fltRx.Match(details);
                if (Enum.TryParse<SimConnectFlowEvent>(name, out var flow))
                {
                    engine.OnFlowEvent(flow, m.Success ? m.Groups[1].Value : "", utc);
                }
            }
            else if (cat == "Telemetry")
            {
                var m = camRx.Match(details);
                if (m.Success)
                {
                    engine.OnTelemetry(new SimTelemetrySnapshot(
                        utc,
                        int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                        0,
                        bool.Parse(m.Groups[4].Value),
                        bool.Parse(m.Groups[5].Value),
                        double.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[7].Value, CultureInfo.InvariantCulture),
                        m.Groups[8].Value));
                }
            }
            else if (cat == "Connection" && name == "Disconnected")
            {
                engine.OnDisconnected(utc, details);
            }

            engine.Tick(utc);
            CheckSnapshot(utc);
        }

        // Both Flight 1 (Apron Cold & Dark -> Walkaround -> Cockpit) and Flight 2 (Runway) must complete cleanly!
        Assert.Equal(2, completedCount);
        Assert.NotNull(flight1CompletedUtc);
        Assert.NotNull(flight2CompletedUtc);
        Assert.True(flight1CompletedUtc!.Value >= flight1CockpitUtc);
        // After Flight 2 completes, verify 2s hold + 0.5s fade-out transitions cleanly back to Idle
        Assert.Equal(LoaderLifecycleState.Idle, engine.LifecycleState);
        // Verify we visited all 6 stages during real MSFS 2024 loads
        Assert.Equal(6, completedStagesSeen.Count);
        // Verify adaptive history recorded both flights
        Assert.Equal(2, engine.Estimator.HistorySeconds.Count);
    }

    [Fact]
    public void AutoHide_HoldsFor2SecondsAt100_ThenFadesSmoothlyToIdle()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:46:00Z");

        engine.OnTelemetry(MakeSnap(t0, cam: 12, simTime: 0, lat: 47.5, lon: -122.3, title: "A320neo"));
        engine.OnSystemEvent(ProbeSystemEventId.Sim, 1, t0.AddSeconds(1));
        engine.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(1));
        engine.OnFlowEvent(SimConnectFlowEvent.FlightStart, "", t0.AddSeconds(12));
        engine.OnFlowEvent(SimConnectFlowEvent.RtcStart, "", t0.AddSeconds(12));
        engine.OnFlowEvent(SimConnectFlowEvent.RtcEnd, "", t0.AddSeconds(13));

        engine.OnTelemetry(MakeSnap(t0.AddSeconds(13.1), cam: 2, simTime: 10.0, lat: 27.9, lon: 120.8, title: "A320neo"));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(13.2), cam: 2, simTime: 10.1, lat: 27.9, lon: 120.8, title: "A320neo"));
        engine.Tick(t0.AddSeconds(13.6));

        var hold1 = engine.GetSnapshot(t0.AddSeconds(15.0)); // +1.4s -> still holding at 100%, Opacity=1
        Assert.Equal(LoaderLifecycleState.CompletedHold, hold1.LifecycleState);
        Assert.Equal(100.0, hold1.EstimatedPercent);
        Assert.Equal(1.0, hold1.Opacity);
        Assert.True(hold1.IsVisible);

        engine.Tick(t0.AddSeconds(15.65)); // +2.05s -> entered FadingOut
        var fading = engine.GetSnapshot(t0.AddSeconds(15.9)); // halfway through 500ms fade
        Assert.Equal(LoaderLifecycleState.FadingOut, fading.LifecycleState);
        Assert.InRange(fading.Opacity, 0.2, 0.8);

        engine.Tick(t0.AddSeconds(16.3)); // after 500ms fade -> Idle & hidden
        var hidden = engine.GetSnapshot(t0.AddSeconds(16.3));
        Assert.Equal(LoaderLifecycleState.Idle, hidden.LifecycleState);
        Assert.False(hidden.IsVisible);
    }

    [Fact]
    public void StuckBeforeAircraftLoaded_CapsAtStage2_AndFlagsStallDiagnostic()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:50:00Z");

        engine.OnTelemetry(MakeSnap(t0, cam: 12, simTime: 0, lat: 47.5, lon: -122.3, title: "737MAX"));
        engine.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(1));
        engine.OnSystemEvent(ProbeSystemEventId.SimStart, 0, t0.AddSeconds(2));

        // 120 seconds pass with NO AircraftLoaded (e.g. hung before aircraft finishes loading)
        var snap = engine.GetSnapshot(t0.AddSeconds(122));
        Assert.Equal(LoadingStage.LoadAircraft, snap.CurrentStage);
        Assert.True(snap.EstimatedPercent <= 27.0, $"Should cap at <=27%, got {snap.EstimatedPercent}");
        Assert.True(snap.IsStalled);
        Assert.Contains("AircraftLoaded", snap.StallDiagnostic);
    }

    [Fact]
    public void StuckInWasmInitAtCam32_CapsAtStage4_NeverFalselyReaches98_AndFlagsStallDiagnostic()
    {
        var engine = new LoadingStateEngine();
        var t0 = DateTimeOffset.Parse("2026-12-23T12:50:00Z");

        engine.OnTelemetry(MakeSnap(t0, cam: 12, simTime: 0, lat: 47.5, lon: -122.3, title: "iFly 737-MAX8"));
        engine.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(1));
        engine.OnSystemEvent(ProbeSystemEventId.SimStart, 0, t0.AddSeconds(2));
        engine.OnFilenameEvent(ProbeSystemEventId.AircraftLoaded, @"E:\...\ifly-aircraft-737max8\aircraft.cfg", t0.AddSeconds(6));
        engine.OnTelemetry(MakeSnap(t0.AddSeconds(7), cam: 32, simTime: 1.0, lat: 27.9, lon: 120.8, title: "iFly 737-MAX8"));

        // 180 seconds pass stuck at Cam=32 (exact iFly WASM Initialising deadlock signature)
        var snap = engine.GetSnapshot(t0.AddSeconds(187));
        Assert.Equal(LoadingStage.BuildTerrainScenery, snap.CurrentStage);
        Assert.True(snap.EstimatedPercent <= 71.0, $"Should cap at <=71%, got {snap.EstimatedPercent}");
        Assert.True(snap.IsStalled);
        Assert.Contains("WASM", snap.StallDiagnostic);
    }

    private static SimTelemetrySnapshot MakeSnap(DateTimeOffset utc, int cam, double simTime, double lat, double lon, string title) =>
        new(utc, cam, simTime, simTime, false, true, lat, lon, title);
}
