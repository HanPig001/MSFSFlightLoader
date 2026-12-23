using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MSFSFlightLoader.Core.Input;
using MSFSFlightLoader.Core.SimConnect;

namespace MSFSFlightLoader.Probe;

internal static class Program
{
    private static readonly Stopwatch Sw = Stopwatch.StartNew();
    private static readonly object LogLock = new();
    private static StreamWriter? _logWriter;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        string? explicitDll = null;
        bool allowLegacy = true;
        bool logClicks = true;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--dll", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                explicitDll = args[++i];
            }
            else if (args[i].Equals("--no-legacy", StringComparison.OrdinalIgnoreCase))
            {
                allowLegacy = false;
            }
            else if (args[i].Equals("--no-clicks", StringComparison.OrdinalIgnoreCase))
            {
                logClicks = false;
            }
        }

        string logDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logDir);
        string logPath = Path.Combine(logDir, $"probe-{DateTime.Now:yyyyMMdd-HHmmss}.jsonl");
        _logWriter = new StreamWriter(logPath, append: false, Encoding.UTF8) { AutoFlush = true };

        Console.WriteLine("============================================================");
        Console.WriteLine(" MSFS Flight Loader V1.0 - Step 1/2 SimConnect Event Probe");
        Console.WriteLine("============================================================");
        Console.WriteLine($"Log file: {logPath}");
        Console.WriteLine("Controls: Press Ctrl+C to stop.");

        SimConnectNative native;
        try
        {
            native = SimConnectNative.Load(explicitDll, allowLegacyFallback: allowLegacy);
        }
        catch (Exception ex)
        {
            WriteEvent("Fatal", "DllLoadFailed", ex.Message);
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            _logWriter.Dispose();
            return 1;
        }

        using (native)
        using (var monitor = new SimConnectMonitor(native, "MSFS Flight Loader Probe"))
        using (var input = new ForegroundInputMonitor(observeMouseClicks: logClicks))
        {
            WriteEvent("Init", "LibraryLoaded",
                $"Path='{native.LibraryInfo.LoadedPath}', OfficialSdk={native.LibraryInfo.IsOfficialSdkPath}, HasFlowApi={native.LibraryInfo.HasFlowApi}");

            if (!native.LibraryInfo.HasFlowApi)
            {
                Console.WriteLine("[WARN] Current SimConnect.dll does NOT export Flow API (SimConnect_SubscribeToFlowEvent).");
                Console.WriteLine("       Install MSFS 2024 SDK Core (C:\\MSFS 2024 SDK) to verify FLT_LOAD / FLT_LOADED / FLIGHT_START.");
            }

            monitor.DiagnosticLogged += ev => WriteEvent(ev.Category, ev.Name, ev.Details);
            monitor.Disconnected += reason => WriteEvent("Connection", "Disconnected", reason);

            int? lastCam = null;
            bool? lastDisabled = null;
            bool? lastOnGround = null;
            string? lastTitle = null;
            double? lastSimTime = null;
            bool? lastAdvancing = null;
            double? lastLat = null;
            double? lastLon = null;
            long lastHeartbeatMs = -10_000;

            monitor.TelemetryReceived += snap =>
            {
                bool advancing = lastSimTime.HasValue && (snap.SimulationTime - lastSimTime.Value) > 0.0005;
                bool coordJump = !lastLat.HasValue || !lastLon.HasValue ||
                                 Math.Abs(snap.PlaneLatitude - lastLat.Value) > 0.01 ||
                                 Math.Abs(snap.PlaneLongitude - lastLon.Value) > 0.01;
                bool discreteChanged =
                    lastCam != snap.CameraState ||
                    lastDisabled != snap.SimDisabled ||
                    lastOnGround != snap.SimOnGround ||
                    !string.Equals(lastTitle, snap.AircraftTitle, StringComparison.Ordinal) ||
                    lastAdvancing != advancing ||
                    coordJump;

                long nowMs = Sw.ElapsedMilliseconds;
                if (discreteChanged || (nowMs - lastHeartbeatMs) >= 3000)
                {
                    string tag = discreteChanged ? "TelemetryChange" : "TelemetryHeartbeat";
                    WriteEvent("Telemetry", tag,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Cam={snap.CameraState}, SimTime={snap.SimulationTime:F3} (adv={advancing}), Disabled={snap.SimDisabled}, Ground={snap.SimOnGround}, Lat={snap.PlaneLatitude:F4}, Lon={snap.PlaneLongitude:F4}, Title='{snap.AircraftTitle}'"));
                    lastHeartbeatMs = nowMs;
                }

                lastCam = snap.CameraState;
                lastDisabled = snap.SimDisabled;
                lastOnGround = snap.SimOnGround;
                lastTitle = snap.AircraftTitle;
                lastSimTime = snap.SimulationTime;
                lastAdvancing = advancing;
                if (coordJump)
                {
                    lastLat = snap.PlaneLatitude;
                    lastLon = snap.PlaneLongitude;
                }
            };

            input.CtrlEnterObserved += _ => WriteEvent("Input", "Ctrl+Enter", "Observed while FlightSimulator2024 in foreground");
            input.ForegroundLeftClickObserved += click =>
            {
                // Highlight clicks in the lower-right area where Free Flight's Start Flight / Fly button lives
                string zone = (click.NormX >= 0.72 && click.NormY >= 0.78) ? "BOTTOM_RIGHT_START_ZONE" : "OTHER";
                WriteEvent("Input", "LeftClick",
                    string.Create(CultureInfo.InvariantCulture,
                        $"Zone={zone}, Norm=({click.NormX:F3},{click.NormY:F3}), Screen=({click.ScreenX},{click.ScreenY}), Win={click.WindowWidth}x{click.WindowHeight}"));
            };

            input.Start();

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            WriteEvent("Connection", "Waiting", "Waiting for Microsoft Flight Simulator 2024 SimConnect server...");
            long lastRetryMs = -10_000;

            while (!cts.IsCancellationRequested)
            {
                if (!monitor.IsConnected)
                {
                    long nowMs = Sw.ElapsedMilliseconds;
                    if (nowMs - lastRetryMs >= 2000)
                    {
                        lastRetryMs = nowMs;
                        if (monitor.TryConnect())
                        {
                            lastCam = null;
                            lastSimTime = null;
                            lastAdvancing = null;
                            lastTitle = null;
                        }
                    }
                    Thread.Sleep(100);
                    continue;
                }

                int count = monitor.PollMessages(64);
                if (count == 0)
                {
                    Thread.Sleep(25);
                }
            }

            WriteEvent("Shutdown", "Stopped", "Probe exited cleanly.");
        }

        _logWriter.Dispose();
        return 0;
    }

    private static void WriteEvent(string category, string name, string details)
    {
        long elapsedMs = Sw.ElapsedMilliseconds;
        string localTime = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        string line = $"[{localTime} +{elapsedMs,8}ms] [{category,-19}] {name,-22} | {details}";
        string json = JsonSerializer.Serialize(new
        {
            utc = DateTimeOffset.UtcNow,
            local = localTime,
            elapsedMs,
            category,
            name,
            details
        });

        lock (LogLock)
        {
            Console.WriteLine(line);
            _logWriter?.WriteLine(json);
        }
    }
}
