using System.Runtime.InteropServices;

namespace MSFSFlightLoader.Core.SimConnect;

public sealed class SimConnectMonitor : IDisposable
{
    private readonly SimConnectNative _native;
    private readonly string _appName;
    private IntPtr _hSimConnect;
    private bool _connected;
    private bool _disposed;

    public SimConnectLibraryInfo LibraryInfo => _native.LibraryInfo;
    public bool IsConnected => _connected;

    public event Action<SimOpenInfo>? Opened;
    public event Action<string>? Disconnected;
    public event Action<SimConnectFlowEvent, string, DateTimeOffset>? FlowEventReceived;
    public event Action<ProbeSystemEventId, uint, DateTimeOffset>? SystemEventReceived;
    public event Action<ProbeSystemEventId, string, uint, DateTimeOffset>? FilenameEventReceived;
    public event Action<ProbeSystemStateRequestId, uint, float, string, DateTimeOffset>? SystemStateReceived;
    public event Action<SimTelemetrySnapshot>? TelemetryReceived;
    public event Action<SimMonitorEvent>? DiagnosticLogged;

    public SimConnectMonitor(SimConnectNative native, string appName = "MSFS Flight Loader")
    {
        _native = native;
        _appName = appName;
    }

    public bool TryConnect()
    {
        if (_connected)
        {
            return true;
        }

        int hr = _native.Open(out IntPtr handle, _appName);
        if (hr < 0 || handle == IntPtr.Zero)
        {
            return false;
        }

        _hSimConnect = handle;
        _connected = true;
        Log("Connection", "OpenCallSucceeded", $"Handle=0x{handle.ToInt64():X}, Dll={_native.LibraryInfo.LoadedPath}, HasFlowApi={_native.LibraryInfo.HasFlowApi}");

        SubscribeAll();
        return true;
    }

    private void SubscribeAll()
    {
        void TrySub(ProbeSystemEventId id, string name)
        {
            int hr = _native.SubscribeToSystemEvent(_hSimConnect, id, name);
            Log("Subscribe", $"SystemEvent:{name}", $"EventId={(uint)id}, HR=0x{hr:X8}");
        }

        TrySub(ProbeSystemEventId.FlightLoaded, "FlightLoaded");
        TrySub(ProbeSystemEventId.AircraftLoaded, "AircraftLoaded");
        TrySub(ProbeSystemEventId.Sim, "Sim");
        TrySub(ProbeSystemEventId.View, "View");
        TrySub(ProbeSystemEventId.SimStart, "SimStart");
        TrySub(ProbeSystemEventId.SimStop, "SimStop");
        TrySub(ProbeSystemEventId.PauseEx1, "Pause_EX1");

        if (_native.TrySubscribeToFlowEvent(_hSimConnect, out int flowHr))
        {
            Log("Subscribe", "FlowAPI", $"SimConnect_SubscribeToFlowEvent OK (HR=0x{flowHr:X8})");
        }
        else
        {
            Log("Subscribe", "FlowAPI", $"Unavailable or failed (HasFlowApi={_native.LibraryInfo.HasFlowApi}, HR=0x{flowHr:X8})");
        }

        // Initial system state snapshots
        RequestState(ProbeSystemStateRequestId.FlightLoaded, "FlightLoaded");
        RequestState(ProbeSystemStateRequestId.AircraftLoaded, "AircraftLoaded");
        RequestState(ProbeSystemStateRequestId.Sim, "Sim");

        // Telemetry SimVar definition (must match FlightTelemetryWire & SimConnectPacketParser exactly)
        uint defId = SimConnectConstants.TelemetryDefineId;
        _native.AddToDataDefinition(_hSimConnect, defId, "CAMERA STATE", "number", SimConnectDataType.Float64);
        _native.AddToDataDefinition(_hSimConnect, defId, "SIMULATION TIME", "seconds", SimConnectDataType.Float64);
        _native.AddToDataDefinition(_hSimConnect, defId, "ABSOLUTE TIME", "seconds", SimConnectDataType.Float64);
        _native.AddToDataDefinition(_hSimConnect, defId, "SIM DISABLED", "bool", SimConnectDataType.Int32);
        _native.AddToDataDefinition(_hSimConnect, defId, "SIM ON GROUND", "bool", SimConnectDataType.Int32);
        _native.AddToDataDefinition(_hSimConnect, defId, "PLANE LATITUDE", "degrees", SimConnectDataType.Float64);
        _native.AddToDataDefinition(_hSimConnect, defId, "PLANE LONGITUDE", "degrees", SimConnectDataType.Float64);
        _native.AddToDataDefinition(_hSimConnect, defId, "TITLE", null, SimConnectDataType.String256);

        // Request at visual frame with interval=6 (~5-10 Hz) so we detect SimTime Δt and CAMERA STATE swiftly with minimal overhead.
        int reqHr = _native.RequestDataOnSimObject(
            _hSimConnect,
            SimConnectConstants.TelemetryRequestId,
            defId,
            SimConnectConstants.ObjectIdUser,
            SimConnectPeriod.VisualFrame,
            SimConnectDataRequestFlag.Default,
            origin: 0,
            interval: 6,
            limit: 0);
        Log("Subscribe", "TelemetryData", $"HR=0x{reqHr:X8}");
    }

    public void RequestState(ProbeSystemStateRequestId requestId, string stateName)
    {
        if (!_connected)
        {
            return;
        }
        int hr = _native.RequestSystemState(_hSimConnect, requestId, stateName);
        Log("Request", $"SystemState:{stateName}", $"ReqId={(uint)requestId}, HR=0x{hr:X8}");
    }

    public int PollMessages(int maxMessages = 64)
    {
        if (!_connected || _hSimConnect == IntPtr.Zero)
        {
            return 0;
        }

        int processed = 0;
        while (processed < maxMessages)
        {
            int hr = _native.GetNextDispatch(_hSimConnect, out IntPtr pData, out uint cbData);
            if (hr < 0 || pData == IntPtr.Zero || cbData < 12)
            {
                break;
            }

            processed++;
            var now = DateTimeOffset.UtcNow;
            byte[] copy = new byte[cbData];
            Marshal.Copy(pData, copy, 0, (int)cbData);
            DispatchPacket(copy, now);
        }

        return processed;
    }

    public void DispatchPacket(ReadOnlySpan<byte> buffer, DateTimeOffset timestampUtc)
    {
        var header = SimConnectPacketParser.ReadHeader(buffer);
        var recvId = (SimConnectRecvId)header.DwID;

        switch (recvId)
        {
            case SimConnectRecvId.Open:
            {
                var info = SimConnectPacketParser.ParseOpen(buffer);
                Log("SimConnect", "OPEN", $"App='{info.ApplicationName}' v{info.ApplicationVersion} (build {info.ApplicationBuild}), SC v{info.SimConnectVersion}.{info.SimConnectBuild}");
                Opened?.Invoke(info);
                break;
            }
            case SimConnectRecvId.Quit:
            {
                Log("SimConnect", "QUIT", "Simulator signaled quit.");
                Disconnect("Simulator QUIT");
                break;
            }
            case SimConnectRecvId.Exception:
            {
                var (ex, sendId, idx) = SimConnectPacketParser.ParseException(buffer);
                Log("SimConnect", "EXCEPTION", $"Code={ex}, SendID={sendId}, Index={idx}");
                break;
            }
            case SimConnectRecvId.Event:
            {
                var (_, evId, data) = SimConnectPacketParser.ParseEvent(buffer);
                var sysId = (ProbeSystemEventId)evId;
                Log("SystemEvent", sysId.ToString(), $"Data={data} (0x{data:X})");
                SystemEventReceived?.Invoke(sysId, data, timestampUtc);
                break;
            }
            case SimConnectRecvId.EventFilename:
            {
                var (_, evId, _, fileName, flags) = SimConnectPacketParser.ParseEventFilename(buffer);
                var sysId = (ProbeSystemEventId)evId;
                Log("SystemEventFilename", sysId.ToString(), $"File='{fileName}', Flags=0x{flags:X}");
                FilenameEventReceived?.Invoke(sysId, fileName, flags, timestampUtc);
                break;
            }
            case SimConnectRecvId.SystemState:
            {
                var (reqId, intVal, fltVal, strVal) = SimConnectPacketParser.ParseSystemState(buffer);
                var stId = (ProbeSystemStateRequestId)reqId;
                Log("SystemState", stId.ToString(), $"Int={intVal}, Float={fltVal:F3}, Str='{strVal}'");
                SystemStateReceived?.Invoke(stId, intVal, fltVal, strVal, timestampUtc);
                break;
            }
            case SimConnectRecvId.FlowEvent:
            {
                var (flowEvent, fltPath) = SimConnectPacketParser.ParseFlowEvent(buffer);
                Log("FlowEvent", flowEvent.ToString(), $"FltPath='{fltPath}'");
                FlowEventReceived?.Invoke(flowEvent, fltPath, timestampUtc);
                break;
            }
            case SimConnectRecvId.SimObjectData:
            {
                var (reqId, _, _, snap) = SimConnectPacketParser.ParseTelemetrySimObjectData(buffer, timestampUtc);
                if (reqId == SimConnectConstants.TelemetryRequestId)
                {
                    TelemetryReceived?.Invoke(snap);
                }
                break;
            }
            default:
            {
                Log("SimConnect", $"RECV_ID_{header.DwID}", $"Size={header.DwSize}");
                break;
            }
        }
    }

    public void Disconnect(string reason = "Manual disconnect")
    {
        if (!_connected && _hSimConnect == IntPtr.Zero)
        {
            return;
        }

        _connected = false;
        if (_hSimConnect != IntPtr.Zero)
        {
            try
            {
                _native.TryUnsubscribeToFlowEvent(_hSimConnect, out _);
                _native.Close(_hSimConnect);
            }
            catch
            {
                // ignore teardown exceptions
            }
            _hSimConnect = IntPtr.Zero;
        }
        Disconnected?.Invoke(reason);
    }

    private void Log(string category, string name, string details)
    {
        DiagnosticLogged?.Invoke(new SimMonitorEvent(DateTimeOffset.UtcNow, category, name, details));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Disconnect("Disposed");
    }
}
