using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MSFSFlightLoader.Core.Estimation;
using MSFSFlightLoader.Core.Input;
using MSFSFlightLoader.Core.Localization;
using MSFSFlightLoader.Core.SimConnect;
using MSFSFlightLoader.Core.StateMachine;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;

namespace MSFSFlightLoader.App;

public partial class App : WpfApplication
{
    private const string SingleInstanceMutexName = @"Local\MSFSFlightLoader_V1_SingleInstance";

    private Mutex? _instanceMutex;
    private AppStrings _strings = AppStrings.Current;
    private OverlayWindow? _overlayWindow;
    private SimConnectNative? _native;
    private SimConnectMonitor? _monitor;
    private ForegroundInputMonitor? _inputMonitor;
    private LoadingStateEngine? _engine;
    private DispatcherTimer? _uiTimer;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _statusMenuItem;

    private readonly object _stateLock = new();
    private DateTimeOffset _lastReconnectAttemptUtc = DateTimeOffset.MinValue;
    private int _savedHistoryCount;

    // Optional preview mode for verifying layout/DPI without MSFS running
    private bool _previewRunning;
    private DateTimeOffset _previewStartUtc;
    private bool _autoExitAfterPreview;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool createdNew;
        _instanceMutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        string? explicitDll = null;
        string? explicitLang = null;
        bool startInPreview = false;
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i].Equals("--dll", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                explicitDll = e.Args[++i];
            }
            else if (e.Args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                explicitLang = e.Args[++i];
            }
            else if (e.Args[i].Equals("--preview", StringComparison.OrdinalIgnoreCase))
            {
                startInPreview = true;
            }
            else if (e.Args[i].Equals("--preview-once", StringComparison.OrdinalIgnoreCase))
            {
                startInPreview = true;
                _autoExitAfterPreview = true;
            }
        }

        AppLanguage lang = !string.IsNullOrWhiteSpace(explicitLang)
            ? AppStrings.ResolveLanguageCode(explicitLang)
            : AppStrings.DetectSystemLanguage();
        AppStrings.SetLanguage(lang);
        _strings = AppStrings.Current;

        var initialHistory = HistoryStore.Load();
        _savedHistoryCount = initialHistory.Count;
        var estimator = new ProgressEstimator(initialHistory);
        _engine = new LoadingStateEngine(estimator, strings: _strings);

        _overlayWindow = new OverlayWindow(_strings);
        SetupTrayIcon();

        try
        {
            _native = SimConnectNative.Load(explicitDll, allowLegacyFallback: true);
            _engine.SetFlowApiAvailable(_native.LibraryInfo.HasFlowApi);
            _monitor = new SimConnectMonitor(_native, "MSFS Flight Loader V1.0");
            WireMonitorEvents(_monitor);
            UpdateTrayStatus(_native.LibraryInfo.HasFlowApi
                ? _strings.TrayWaitingFlow
                : _strings.TrayWaitingLegacy);
        }
        catch (Exception ex)
        {
            UpdateTrayStatus(_strings.FormatTrayDllFailed(ex.Message));
        }

        _inputMonitor = new ForegroundInputMonitor(observeMouseClicks: true);
        _inputMonitor.CtrlEnterObserved += utc =>
        {
            lock (_stateLock)
            {
                _engine?.OnCtrlEnter(utc);
            }
        };
        _inputMonitor.ForegroundLeftClickObserved += click =>
        {
            lock (_stateLock)
            {
                _engine?.OnForegroundLeftClick(click);
            }
        };
        _inputMonitor.Start();

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _uiTimer.Tick += OnUiTick;
        _uiTimer.Start();

        if (startInPreview)
        {
            StartPreviewSimulation();
        }
    }

    private void WireMonitorEvents(SimConnectMonitor monitor)
    {
        monitor.Opened += info =>
        {
            Dispatcher.BeginInvoke(() => UpdateTrayStatus(_strings.FormatTrayConnected(info.ApplicationName, monitor.LibraryInfo.HasFlowApi)));
        };

        monitor.Disconnected += reason =>
        {
            lock (_stateLock)
            {
                _engine?.OnDisconnected(DateTimeOffset.UtcNow, reason);
            }
            Dispatcher.BeginInvoke(() => UpdateTrayStatus(_strings.TrayReconnect));
        };

        monitor.FlowEventReceived += (flow, fltPath, utc) =>
        {
            lock (_stateLock)
            {
                _engine?.OnFlowEvent(flow, fltPath, utc);
            }
        };

        monitor.SystemEventReceived += (evId, data, utc) =>
        {
            lock (_stateLock)
            {
                _engine?.OnSystemEvent(evId, data, utc);
            }
        };

        monitor.FilenameEventReceived += (evId, fileName, _, utc) =>
        {
            lock (_stateLock)
            {
                _engine?.OnFilenameEvent(evId, fileName, utc);
            }
        };

        monitor.TelemetryReceived += snap =>
        {
            lock (_stateLock)
            {
                _engine?.OnTelemetry(snap);
            }
        };
    }

    private void OnUiTick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.UtcNow;

        if (_previewRunning)
        {
            RenderPreviewTick(now);
            return;
        }

        if (_monitor is not null)
        {
            if (!_monitor.IsConnected)
            {
                if ((now - _lastReconnectAttemptUtc).TotalSeconds >= 2.0)
                {
                    _lastReconnectAttemptUtc = now;
                    _monitor.TryConnect();
                }
            }
            else
            {
                _monitor.PollMessages(64);
            }
        }

        LoaderSnapshot snapshot;
        IReadOnlyList<double>? historyToSave = null;
        lock (_stateLock)
        {
            _engine!.Tick(now);
            snapshot = _engine.GetSnapshot(now);
            if (_engine.Estimator.HistorySeconds.Count != _savedHistoryCount)
            {
                _savedHistoryCount = _engine.Estimator.HistorySeconds.Count;
                historyToSave = _engine.Estimator.HistorySeconds.ToArray();
            }
        }

        if (historyToSave is not null)
        {
            HistoryStore.Save(historyToSave);
        }

        _overlayWindow?.RenderSnapshot(snapshot);
    }

    private void StartPreviewSimulation()
    {
        _previewRunning = true;
        _previewStartUtc = DateTimeOffset.UtcNow;
    }

    private void RenderPreviewTick(DateTimeOffset now)
    {
        double sec = (now - _previewStartUtc).TotalSeconds;
        LoaderSnapshot snap;
        if (sec < 3.6)
        {
            double pct = Math.Min(96.0, 5.0 + sec * 26.0);
            var stage = (LoadingStage)Math.Clamp((int)(sec / 0.6), 0, 5);
            var stages = LoadingStageCatalog.Definitions.Select((d, idx) => new StageItemView(
                d.Stage,
                _strings.StageLabel(d.Stage),
                idx < (int)stage ? StageItemStatus.Completed : (idx == (int)stage ? StageItemStatus.InProgress : StageItemStatus.Pending)
            )).ToArray();

            snap = new LoaderSnapshot(
                LoaderLifecycleState.Loading,
                IsVisible: true,
                Opacity: 1.0,
                EstimatedPercent: pct,
                CurrentStage: stage,
                CurrentStageLabel: _strings.StageLabel(stage),
                StatusSubtitle: _strings.FormatPreviewStageSubtitle(stage),
                TriggerSource: "Preview",
                WaitingForCockpitBoard: false,
                IsStalled: false,
                StallDiagnostic: string.Empty,
                Elapsed: TimeSpan.FromSeconds(sec * 10),
                ExpectedTotal: TimeSpan.FromSeconds(35),
                ExpectedFromHistory: false,
                Stages: stages);
        }
        else if (sec < 5.6)
        {
            var stages = LoadingStageCatalog.Definitions
                .Select(d => new StageItemView(d.Stage, _strings.StageLabel(d.Stage), StageItemStatus.Completed))
                .ToArray();
            snap = new LoaderSnapshot(
                LoaderLifecycleState.CompletedHold,
                IsVisible: true,
                Opacity: 1.0,
                EstimatedPercent: 100.0,
                CurrentStage: LoadingStage.InitializeCockpit,
                CurrentStageLabel: _strings.StageCompleteTitle,
                StatusSubtitle: _strings.PreviewCompleteSubtitle,
                TriggerSource: "Preview",
                WaitingForCockpitBoard: false,
                IsStalled: false,
                StallDiagnostic: string.Empty,
                Elapsed: TimeSpan.FromSeconds(36),
                ExpectedTotal: TimeSpan.FromSeconds(35),
                ExpectedFromHistory: false,
                Stages: stages);
        }
        else if (sec < 6.1)
        {
            double op = Math.Clamp(1.0 - (sec - 5.6) / 0.5, 0.0, 1.0);
            var stages = LoadingStageCatalog.Definitions
                .Select(d => new StageItemView(d.Stage, _strings.StageLabel(d.Stage), StageItemStatus.Completed))
                .ToArray();
            snap = new LoaderSnapshot(
                LoaderLifecycleState.FadingOut,
                IsVisible: op > 0.001,
                Opacity: op,
                EstimatedPercent: 100.0,
                CurrentStage: LoadingStage.InitializeCockpit,
                CurrentStageLabel: _strings.StageCompleteTitle,
                StatusSubtitle: _strings.PreviewFadingSubtitle,
                TriggerSource: "Preview",
                WaitingForCockpitBoard: false,
                IsStalled: false,
                StallDiagnostic: string.Empty,
                Elapsed: TimeSpan.FromSeconds(36),
                ExpectedTotal: TimeSpan.FromSeconds(35),
                ExpectedFromHistory: false,
                Stages: stages);
        }
        else
        {
            _previewRunning = false;
            _overlayWindow?.RenderSnapshot(_engine!.GetSnapshot(now));
            if (_autoExitAfterPreview)
            {
                Shutdown(0);
            }
            return;
        }

        _overlayWindow?.RenderSnapshot(snap);
    }

    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        _statusMenuItem = new Forms.ToolStripMenuItem(_strings.TrayInitializing) { Enabled = false };
        menu.Items.Add(_statusMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var previewItem = new Forms.ToolStripMenuItem(_strings.TrayPreview);
        previewItem.Click += (_, _) => Dispatcher.BeginInvoke(StartPreviewSimulation);
        menu.Items.Add(previewItem);

        var openDataItem = new Forms.ToolStripMenuItem(_strings.TrayOpenDataFolder);
        openDataItem.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(HistoryStore.HistoryDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", HistoryStore.HistoryDirectory) { UseShellExecute = true });
            }
            catch
            {
                // ignore shell open failure
            }
        };
        menu.Items.Add(openDataItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        var exitItem = new Forms.ToolStripMenuItem(_strings.TrayExit);
        exitItem.Click += (_, _) => Dispatcher.BeginInvoke(() => Shutdown(0));
        menu.Items.Add(exitItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = Drawing.SystemIcons.Application,
            Text = "MSFS Flight Loader V1.0",
            ContextMenuStrip = menu,
            Visible = true
        };
    }

    private void UpdateTrayStatus(string text)
    {
        if (_statusMenuItem is not null)
        {
            _statusMenuItem.Text = text;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _uiTimer?.Stop();
        _inputMonitor?.Dispose();
        _monitor?.Dispose();
        _native?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _overlayWindow?.Close();
        if (_instanceMutex is not null)
        {
            try { _instanceMutex.ReleaseMutex(); } catch { }
            _instanceMutex.Dispose();
        }
        base.OnExit(e);
    }
}
