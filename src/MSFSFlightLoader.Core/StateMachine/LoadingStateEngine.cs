using MSFSFlightLoader.Core.Estimation;
using MSFSFlightLoader.Core.Input;
using MSFSFlightLoader.Core.Localization;
using MSFSFlightLoader.Core.SimConnect;

namespace MSFSFlightLoader.Core.StateMachine;

/// <summary>
/// Six-stage MSFS 2024 Free Flight loading state machine calibrated directly against
/// live MSFS 2024 (1.9.37.0) SimConnect Flow API + System Events + Telemetry captures.
/// </summary>
public sealed class LoadingStateEngine
{
    public const int CamWorldMapMenu = 12;
    public const int CamCockpit = 2;
    public const int CamExternal = 3;
    public const int CamRtcCinematic = 16;
    public const int CamEscPause = 29;
    public const int CamWalkaroundOrZoom = 30;
    public const int CamLoadingStream = 32;
    public const int CamMenuExit = 34;
    public const int CamTransition = 35;

    public const uint PauseBitEscMenu = 0x08;

    public static readonly TimeSpan PendingStartTimeout = TimeSpan.FromSeconds(6.0);
    public static readonly TimeSpan CockpitStabilityDebounce = TimeSpan.FromMilliseconds(350);
    public static readonly TimeSpan CompletedHoldDuration = TimeSpan.FromSeconds(2.0);
    public static readonly TimeSpan FadeOutDuration = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan StallWarningThreshold = TimeSpan.FromSeconds(45.0);

    private readonly ProgressEstimator _estimator;
    private readonly AppStrings _strings;

    private LoaderLifecycleState _lifecycle = LoaderLifecycleState.Idle;
    private LoadingStage _anchoredStage = LoadingStage.PrepareFlight;
    private DateTimeOffset _sessionStartUtc;
    private DateTimeOffset _pendingStartedUtc;
    private DateTimeOffset _lastMilestoneUtc;
    private DateTimeOffset _completedUtc;
    private DateTimeOffset _fadeStartUtc;
    private TimeSpan _finalElapsed = TimeSpan.Zero;
    private string _triggerSource = string.Empty;
    private string _statusSubtitle = string.Empty;

    // Live simulator state tracking
    private bool _flowApiAvailable = true;
    private bool _hasReachedWorldMap;
    private int? _lastCameraState;
    private bool _simRunning;
    private uint _pauseFlags;
    private double? _lastSimTime;
    private bool _simTimeAdvancing;
    private double? _lastMenuLat;
    private double? _lastMenuLon;
    private double? _originLat;
    private double? _originLon;

    // Loading milestone flags for the current flight session
    private bool _sawFlightLoadedEvent;
    private bool _sawAircraftLoadedDuringLoad;
    private bool _sawCam32Streaming;
    private bool _sawPostStreamCam30;
    private bool _sawFlightStart;
    private bool _sawRtcStart;
    private bool _sawRtcEnd;
    private DateTimeOffset? _cockpitStableSinceUtc;

    public LoaderLifecycleState LifecycleState => _lifecycle;
    public ProgressEstimator Estimator => _estimator;

    public LoadingStateEngine(ProgressEstimator? estimator = null, bool flowApiAvailable = true, AppStrings? strings = null)
    {
        _estimator = estimator ?? new ProgressEstimator();
        _flowApiAvailable = flowApiAvailable;
        _strings = strings ?? AppStrings.Current;
    }

    public void SetFlowApiAvailable(bool available) => _flowApiAvailable = available;

    public static bool IsStartFlightClickZone(ForegroundClickInfo click)
    {
        // Verified empirically in MSFS 2024: Start Flight button sits in the lower-right / lower-center-right bar
        // (e.g. Norm=(0.641, 0.949) at 1600x1000, and ~0.80..0.95 at 16:9).
        return click.NormX is >= 0.55 and <= 0.98 && click.NormY is >= 0.85 and <= 0.995;
    }

    public static bool IsFreeFlightFltPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        string lower = path.ToLowerInvariant();
        if (lower.Contains("mainmenu.flt"))
        {
            return false;
        }
        return lower.Contains("customflight.flt") ||
               lower.EndsWith("apron.flt") ||
               lower.EndsWith("runway.flt") ||
               lower.EndsWith("approach.flt") ||
               lower.EndsWith("cruise.flt") ||
               lower.EndsWith("final.flt") ||
               lower.EndsWith("taxi.flt") ||
               lower.Contains("freeflight");
    }

    public void OnCtrlEnter(DateTimeOffset nowUtc)
    {
        if (_lifecycle == LoaderLifecycleState.Idle && CanAcceptManualStart())
        {
            BeginPendingStart(nowUtc, "Ctrl+Enter");
        }
    }

    public void OnForegroundLeftClick(ForegroundClickInfo click)
    {
        if (_lifecycle == LoaderLifecycleState.Idle && CanAcceptManualStart() && IsStartFlightClickZone(click))
        {
            BeginPendingStart(click.TimestampUtc, "Start Flight");
        }
    }

    public void OnDisconnected(DateTimeOffset nowUtc, string reason)
    {
        _hasReachedWorldMap = false;
        _lastCameraState = null;
        _simRunning = false;
        _pauseFlags = 0;
        _lastSimTime = null;
        _simTimeAdvancing = false;
        ResetToIdle();
    }

    public void OnSystemEvent(ProbeSystemEventId eventId, uint data, DateTimeOffset nowUtc)
    {
        switch (eventId)
        {
            case ProbeSystemEventId.Sim:
                _simRunning = data != 0;
                if (_lifecycle == LoaderLifecycleState.Loading && _simRunning && _sawFlightLoadedEvent)
                {
                    AdvanceAnchor(LoadingStage.LoadAircraft, _strings.SubtitleSimStart, nowUtc);
                }
                break;

            case ProbeSystemEventId.SimStart:
                _simRunning = true;
                if (_lifecycle == LoaderLifecycleState.Loading && _sawFlightLoadedEvent)
                {
                    AdvanceAnchor(LoadingStage.LoadAircraft, _strings.SubtitleSimStart, nowUtc);
                }
                break;

            case ProbeSystemEventId.SimStop:
                _simRunning = false;
                break;

            case ProbeSystemEventId.PauseEx1:
                _pauseFlags = data;
                if ((_pauseFlags & PauseBitEscMenu) != 0)
                {
                    _cockpitStableSinceUtc = null;
                }
                break;

            case ProbeSystemEventId.View:
                // View Data=2 fires right as cockpit view activates in MSFS 2024
                if (_lifecycle == LoaderLifecycleState.Loading && data == 2 && _sawFlightStart)
                {
                    EvaluateCockpitCompletion(nowUtc, forceCamHint: CamCockpit);
                }
                break;
        }
    }

    public void OnFilenameEvent(ProbeSystemEventId eventId, string fileName, DateTimeOffset nowUtc)
    {
        if (eventId == ProbeSystemEventId.FlightLoaded)
        {
            if (fileName.Contains("MainMenu.FLT", StringComparison.OrdinalIgnoreCase))
            {
                _hasReachedWorldMap = true;
                if (_lifecycle is LoaderLifecycleState.PendingStart or LoaderLifecycleState.Loading)
                {
                    ResetToIdle();
                }
                return;
            }

            if (IsFreeFlightFltPath(fileName))
            {
                ConfirmOrStartLoading(nowUtc, "FlightLoaded", _strings.SubtitleFlightLoaded);
            }
            return;
        }

        if (eventId == ProbeSystemEventId.AircraftLoaded)
        {
            // IMPORTANT: Do NOT trigger loading when previewing aircraft on World Map (Cam=12)!
            if (_lifecycle == LoaderLifecycleState.Loading && _sawFlightLoadedEvent)
            {
                _sawAircraftLoadedDuringLoad = true;
                // AircraftLoaded marks aircraft ready -> moving into Airport/Nav & Scenery streaming
                AdvanceAnchor(LoadingStage.LoadAirportNav, _strings.SubtitleAircraftLoaded, nowUtc);
            }
        }
    }

    public void OnFlowEvent(SimConnectFlowEvent flowEvent, string fltPath, DateTimeOffset nowUtc)
    {
        switch (flowEvent)
        {
            case SimConnectFlowEvent.FltLoad:
                if (IsFreeFlightFltPath(fltPath))
                {
                    if (_lifecycle is LoaderLifecycleState.Idle or LoaderLifecycleState.PendingStart)
                    {
                        ConfirmOrStartLoading(nowUtc, $"Flow:{flowEvent}({fltPath})", _strings.SubtitleFltLoad);
                    }
                    else if (_lifecycle == LoaderLifecycleState.Loading && !_sawFlightLoadedEvent)
                    {
                        _sawFlightLoadedEvent = true;
                    }
                }
                break;

            case SimConnectFlowEvent.FltLoaded:
                if (IsFreeFlightFltPath(fltPath))
                {
                    if (_lifecycle is LoaderLifecycleState.Idle or LoaderLifecycleState.PendingStart)
                    {
                        ConfirmOrStartLoading(nowUtc, $"Flow:{flowEvent}({fltPath})", _strings.SubtitleFltLoaded);
                    }
                    else if (_lifecycle == LoaderLifecycleState.Loading && _sawFlightStart)
                    {
                        AdvanceAnchor(LoadingStage.InitializeCockpit, _strings.SubtitleRtcStart, nowUtc);
                    }
                }
                break;

            case SimConnectFlowEvent.FlightStart:
                if (_lifecycle == LoaderLifecycleState.Loading)
                {
                    _sawFlightStart = true;
                    AdvanceAnchor(LoadingStage.InitializeCockpit, _strings.SubtitleFlightStart, nowUtc);
                }
                break;

            case SimConnectFlowEvent.RtcStart:
                if (_lifecycle == LoaderLifecycleState.Loading)
                {
                    _sawRtcStart = true;
                    AdvanceAnchor(LoadingStage.InitializeCockpit, _strings.SubtitleRtcStart, nowUtc);
                }
                break;

            case SimConnectFlowEvent.RtcEnd:
                if (_lifecycle == LoaderLifecycleState.Loading)
                {
                    _sawRtcEnd = true;
                    _lastMilestoneUtc = nowUtc;
                    _statusSubtitle = _lastCameraState == CamWalkaroundOrZoom
                        ? _strings.SubtitleRtcEndWalkaround
                        : _strings.SubtitleRtcEndCockpit;
                    EvaluateCockpitCompletion(nowUtc);
                }
                break;

            case SimConnectFlowEvent.FlightEnd:
            case SimConnectFlowEvent.BackToMainMenu:
                _hasReachedWorldMap = true;
                if (_lifecycle != LoaderLifecycleState.Idle)
                {
                    ResetToIdle();
                }
                break;
        }
    }

    public void OnTelemetry(SimTelemetrySnapshot snap)
    {
        bool advancing = _lastSimTime.HasValue && (snap.SimulationTime - _lastSimTime.Value) > 0.0005;
        _simTimeAdvancing = advancing;
        _lastSimTime = snap.SimulationTime;
        _lastCameraState = snap.CameraState;

        if (snap.CameraState == CamWorldMapMenu)
        {
            _hasReachedWorldMap = true;
            _lastMenuLat = snap.PlaneLatitude;
            _lastMenuLon = snap.PlaneLongitude;
            // If we were actively loading and MSFS aborted back to World Map (Cam=12) after loading started
            if (_lifecycle == LoaderLifecycleState.Loading && _sawCam32Streaming)
            {
                ResetToIdle();
                return;
            }
            return;
        }

        if (_lifecycle != LoaderLifecycleState.Loading)
        {
            return;
        }

        // Track airport coordinate jump during load
        if (_originLat.HasValue && _originLon.HasValue)
        {
            if (Math.Abs(snap.PlaneLatitude - _originLat.Value) > 0.01 ||
                Math.Abs(snap.PlaneLongitude - _originLon.Value) > 0.01)
            {
                AdvanceAnchor(LoadingStage.LoadAirportNav, _strings.SubtitleCoordsJump, snap.TimestampUtc);
            }
        }
        else if (Math.Abs(snap.PlaneLatitude) > 0.001 || Math.Abs(snap.PlaneLongitude) > 0.001)
        {
            _originLat = snap.PlaneLatitude;
            _originLon = snap.PlaneLongitude;
        }

        // Empirically verified MSFS 2024 camera milestones:
        // Cam=32: heavy world / terrain streaming
        if (snap.CameraState == CamLoadingStream && _sawFlightLoadedEvent)
        {
            if (!_sawCam32Streaming)
            {
                _sawCam32Streaming = true;
                _lastMilestoneUtc = snap.TimestampUtc;
            }
            if (_sawAircraftLoadedDuringLoad)
            {
                AdvanceAnchor(LoadingStage.BuildTerrainScenery, _strings.SubtitleCam32Streaming, snap.TimestampUtc);
            }
        }
        // Cam 32 -> Cam 30: streaming finished, aerial zoom / pre-flight prep
        else if (snap.CameraState == CamWalkaroundOrZoom && _sawCam32Streaming && !_sawPostStreamCam30)
        {
            _sawPostStreamCam30 = true;
            AdvanceAnchor(LoadingStage.SyncWeatherTraffic, _strings.SubtitleCam30Weather, snap.TimestampUtc);
        }
        else if (snap.CameraState == CamRtcCinematic && _sawFlightStart)
        {
            AdvanceAnchor(LoadingStage.InitializeCockpit, _strings.SubtitleRtcStart, snap.TimestampUtc);
        }

        EvaluateCockpitCompletion(snap.TimestampUtc, snap);
    }

    public void Tick(DateTimeOffset nowUtc)
    {
        if (_lifecycle == LoaderLifecycleState.PendingStart)
        {
            if ((nowUtc - _pendingStartedUtc) >= PendingStartTimeout)
            {
                // User pressed Ctrl+Enter or clicked bottom area without triggering an actual flight load
                ResetToIdle();
            }
            return;
        }

        if (_lifecycle == LoaderLifecycleState.Loading)
        {
            EvaluateCockpitCompletion(nowUtc);
            return;
        }

        if (_lifecycle == LoaderLifecycleState.CompletedHold)
        {
            if ((nowUtc - _completedUtc) >= CompletedHoldDuration)
            {
                _lifecycle = LoaderLifecycleState.FadingOut;
                _fadeStartUtc = nowUtc;
            }
            return;
        }

        if (_lifecycle == LoaderLifecycleState.FadingOut)
        {
            if ((nowUtc - _fadeStartUtc) >= FadeOutDuration)
            {
                ResetToIdle();
            }
        }
    }

    public LoaderSnapshot GetSnapshot(DateTimeOffset nowUtc)
    {
        if (_lifecycle == LoaderLifecycleState.Idle)
        {
            return new LoaderSnapshot(
                LifecycleState: LoaderLifecycleState.Idle,
                IsVisible: false,
                Opacity: 0.0,
                EstimatedPercent: 0.0,
                CurrentStage: LoadingStage.PrepareFlight,
                CurrentStageLabel: _strings.StageLabel(LoadingStage.PrepareFlight),
                StatusSubtitle: string.Empty,
                TriggerSource: string.Empty,
                WaitingForCockpitBoard: false,
                IsStalled: false,
                StallDiagnostic: string.Empty,
                Elapsed: TimeSpan.Zero,
                ExpectedTotal: _estimator.ExpectedDuration,
                ExpectedFromHistory: _estimator.ExpectedFromHistory,
                Stages: BuildStageList(LoadingStage.PrepareFlight, allCompleted: false));
        }

        if (_lifecycle is LoaderLifecycleState.CompletedHold or LoaderLifecycleState.FadingOut)
        {
            double opacity = 1.0;
            if (_lifecycle == LoaderLifecycleState.FadingOut)
            {
                double t = Math.Clamp((nowUtc - _fadeStartUtc).TotalMilliseconds / FadeOutDuration.TotalMilliseconds, 0.0, 1.0);
                opacity = 1.0 - t;
            }
            return new LoaderSnapshot(
                LifecycleState: _lifecycle,
                IsVisible: opacity > 0.001,
                Opacity: opacity,
                EstimatedPercent: 100.0,
                CurrentStage: LoadingStage.InitializeCockpit,
                CurrentStageLabel: _strings.StageCompleteTitle,
                StatusSubtitle: _strings.SubtitleComplete,
                TriggerSource: _triggerSource,
                WaitingForCockpitBoard: false,
                IsStalled: false,
                StallDiagnostic: string.Empty,
                Elapsed: _finalElapsed,
                ExpectedTotal: _estimator.ExpectedDuration,
                ExpectedFromHistory: _estimator.ExpectedFromHistory,
                Stages: BuildStageList(LoadingStage.InitializeCockpit, allCompleted: true));
        }

        TimeSpan elapsed = nowUtc > _sessionStartUtc ? nowUtc - _sessionStartUtc : TimeSpan.Zero;
        (LoadingStage maxStage, double maxPct, string gateWaitDesc) = ComputeCurrentGateCeiling();
        (double pct, LoadingStage stage) = _estimator.Evaluate(elapsed, _anchoredStage, isComplete: false, maxStage, maxPct);

        bool waitingBoard = _sawFlightStart && _sawRtcEnd && _lastCameraState == CamWalkaroundOrZoom;
        TimeSpan sinceMilestone = nowUtc > _lastMilestoneUtc ? nowUtc - _lastMilestoneUtc : TimeSpan.Zero;
        bool isStalled = _lifecycle == LoaderLifecycleState.Loading && !waitingBoard && sinceMilestone >= StallWarningThreshold;
        string stallDiag = isStalled
            ? _strings.FormatStallDiagnostic((int)sinceMilestone.TotalSeconds, gateWaitDesc, _lastCameraState)
            : string.Empty;

        string subtitle = string.IsNullOrWhiteSpace(_statusSubtitle)
            ? _strings.FormatFallbackStageSubtitle(stage)
            : _statusSubtitle;

        return new LoaderSnapshot(
            LifecycleState: _lifecycle,
            IsVisible: true,
            Opacity: 1.0,
            EstimatedPercent: pct,
            CurrentStage: stage,
            CurrentStageLabel: _strings.StageLabel(stage),
            StatusSubtitle: subtitle,
            TriggerSource: _triggerSource,
            WaitingForCockpitBoard: waitingBoard,
            IsStalled: isStalled,
            StallDiagnostic: stallDiag,
            Elapsed: elapsed,
            ExpectedTotal: _estimator.ExpectedDuration,
            ExpectedFromHistory: _estimator.ExpectedFromHistory,
            Stages: BuildStageList(stage, allCompleted: false));
    }

    /// <summary>
    /// Enforces hard official-event gate ceilings so time-based estimation can NEVER falsely
    /// climb to 98% when the simulator is actually deadlocked in an earlier stage (e.g. WASM init).
    /// </summary>
    private (LoadingStage MaxStage, double MaxPercent, string GateWaitDesc) ComputeCurrentGateCeiling()
    {
        if (_lifecycle == LoaderLifecycleState.PendingStart || !_sawFlightLoadedEvent)
        {
            return (LoadingStage.PrepareFlight, 11.0, _strings.GateWaitFlightLoaded);
        }

        if (!_sawAircraftLoadedDuringLoad && !_sawFlightStart)
        {
            return (LoadingStage.LoadAircraft, 27.0, _strings.GateWaitAircraftLoaded);
        }

        if (_flowApiAvailable)
        {
            if (!_sawPostStreamCam30 && !_sawFlightStart)
            {
                return (LoadingStage.BuildTerrainScenery, 71.0, _strings.GateWaitSceneryOrWasm);
            }

            if (!_sawFlightStart)
            {
                return (LoadingStage.SyncWeatherTraffic, 85.0, _strings.GateWaitFlightStart);
            }
        }

        return (LoadingStage.InitializeCockpit, ProgressEstimator.MaxPreCompletePercent, _strings.GateWaitCockpit);
    }

    private bool CanAcceptManualStart()
    {
        // Only accept manual Start Flight / Ctrl+Enter triggers when sitting on World Map (Cam=12)
        // so we NEVER falsely trigger during initial game boot or in-flight menus.
        return _hasReachedWorldMap && _lastCameraState == CamWorldMapMenu;
    }

    private void BeginPendingStart(DateTimeOffset nowUtc, string source)
    {
        _estimator.ResetSession();
        ResetMilestones();
        _lifecycle = LoaderLifecycleState.PendingStart;
        _anchoredStage = LoadingStage.PrepareFlight;
        _sessionStartUtc = nowUtc;
        _pendingStartedUtc = nowUtc;
        _lastMilestoneUtc = nowUtc;
        _triggerSource = source;
        _statusSubtitle = _strings.FormatPendingStartSubtitle(source);
    }

    private void ConfirmOrStartLoading(DateTimeOffset nowUtc, string source, string subtitle)
    {
        if (_lifecycle == LoaderLifecycleState.PendingStart)
        {
            // Keep original sessionStartUtc from Ctrl+Enter / Start Flight click so elapsed time is exact!
            _lifecycle = LoaderLifecycleState.Loading;
            _sawFlightLoadedEvent = true;
            _lastMilestoneUtc = nowUtc;
            _triggerSource = $"{_triggerSource} → {source}";
            _statusSubtitle = subtitle;
            return;
        }

        _estimator.ResetSession();
        ResetMilestones();
        _lifecycle = LoaderLifecycleState.Loading;
        _anchoredStage = LoadingStage.PrepareFlight;
        _sessionStartUtc = nowUtc;
        _lastMilestoneUtc = nowUtc;
        _sawFlightLoadedEvent = true;
        _triggerSource = source;
        _statusSubtitle = subtitle;
    }

    private void AdvanceAnchor(LoadingStage target, string subtitle, DateTimeOffset nowUtc)
    {
        if ((int)target > (int)_anchoredStage)
        {
            _anchoredStage = target;
            _lastMilestoneUtc = nowUtc;
        }
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            _statusSubtitle = subtitle;
        }
    }

    private void EvaluateCockpitCompletion(DateTimeOffset nowUtc, SimTelemetrySnapshot? snap = null, int? forceCamHint = null)
    {
        if (_lifecycle != LoaderLifecycleState.Loading)
        {
            return;
        }

        int cam = forceCamHint ?? snap?.CameraState ?? _lastCameraState ?? -1;
        bool simDisabled = snap?.SimDisabled ?? false;
        bool escPaused = (_pauseFlags & PauseBitEscMenu) != 0;

        // Compound condition verified against live MSFS 2024 captures:
        // 1. Flight load + FlightStart occurred (and if RtcStart fired, RtcEnd also finished)
        // 2. Sim running, not disabled, not ESC-paused
        // 3. Camera is in active aircraft view: Cockpit (2), OR External (3) once RtcEnd has fired
        //    (explicitly excludes Walkaround=30, RTC=16, Loading=32/35, WorldMap=12, Esc=29/34)
        // 4. SimulationTime is advancing (or View=2 just explicitly fired after FlightStart)
        bool flowReady = _flowApiAvailable
            ? (_sawFlightLoadedEvent && _sawFlightStart && (!_sawRtcStart || _sawRtcEnd))
            : (_sawFlightLoadedEvent && (_sawCam32Streaming || _sawAircraftLoadedDuringLoad));
        bool cameraInAircraft = cam == CamCockpit || (_flowApiAvailable && cam == CamExternal && _sawRtcEnd);
        bool timeOk = _simTimeAdvancing || forceCamHint == CamCockpit;

        bool readyNow = flowReady && _simRunning && !simDisabled && !escPaused && cameraInAircraft && timeOk;

        if (!readyNow)
        {
            _cockpitStableSinceUtc = null;
            return;
        }

        if (_cockpitStableSinceUtc is null)
        {
            _cockpitStableSinceUtc = nowUtc;
            return;
        }

        if ((nowUtc - _cockpitStableSinceUtc.Value) >= CockpitStabilityDebounce)
        {
            CompleteSession(nowUtc);
        }
    }

    private void CompleteSession(DateTimeOffset nowUtc)
    {
        _finalElapsed = nowUtc > _sessionStartUtc ? nowUtc - _sessionStartUtc : TimeSpan.Zero;
        _estimator.Evaluate(_finalElapsed, LoadingStage.InitializeCockpit, isComplete: true);
        _estimator.RecordCompletedDuration(_finalElapsed);
        _lifecycle = LoaderLifecycleState.CompletedHold;
        _completedUtc = nowUtc;
        _statusSubtitle = _strings.SubtitleComplete;
    }

    private void ResetMilestones()
    {
        _sawFlightLoadedEvent = false;
        _sawAircraftLoadedDuringLoad = false;
        _sawCam32Streaming = false;
        _sawPostStreamCam30 = false;
        _sawFlightStart = false;
        _sawRtcStart = false;
        _sawRtcEnd = false;
        _cockpitStableSinceUtc = null;
        _originLat = _lastMenuLat;
        _originLon = _lastMenuLon;
        _finalElapsed = TimeSpan.Zero;
    }

    private void ResetToIdle()
    {
        _lifecycle = LoaderLifecycleState.Idle;
        _anchoredStage = LoadingStage.PrepareFlight;
        _triggerSource = string.Empty;
        _statusSubtitle = string.Empty;
        _estimator.ResetSession();
        ResetMilestones();
    }

    private IReadOnlyList<StageItemView> BuildStageList(LoadingStage current, bool allCompleted)
    {
        var list = new StageItemView[LoadingStageCatalog.Definitions.Count];
        for (int i = 0; i < LoadingStageCatalog.Definitions.Count; i++)
        {
            var def = LoadingStageCatalog.Definitions[i];
            StageItemStatus status;
            if (allCompleted || i < (int)current)
            {
                status = StageItemStatus.Completed;
            }
            else if (i == (int)current)
            {
                status = StageItemStatus.InProgress;
            }
            else
            {
                status = StageItemStatus.Pending;
            }
            list[i] = new StageItemView(def.Stage, _strings.StageLabel(def.Stage), status);
        }
        return list;
    }
}
