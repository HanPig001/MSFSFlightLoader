using System.Runtime.InteropServices;

namespace MSFSFlightLoader.Core.SimConnect;

public sealed record SimConnectLibraryInfo(
    string LoadedPath,
    bool IsOfficialSdkPath,
    bool HasFlowApi);

/// <summary>
/// Dynamic x64 loader for native SimConnect.dll with automatic MSFS 2024 Flow API capability detection.
/// </summary>
public sealed class SimConnectNative : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int OpenDelegate(
        out IntPtr phSimConnect,
        [MarshalAs(UnmanagedType.LPStr)] string szName,
        IntPtr hWnd,
        uint userEventWin32,
        IntPtr hEventHandle,
        uint configIndex);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CloseDelegate(IntPtr hSimConnect);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetNextDispatchDelegate(IntPtr hSimConnect, out IntPtr ppData, out uint pcbData);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int SubscribeToSystemEventDelegate(
        IntPtr hSimConnect,
        uint eventId,
        [MarshalAs(UnmanagedType.LPStr)] string systemEventName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UnsubscribeFromSystemEventDelegate(IntPtr hSimConnect, uint eventId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int RequestSystemStateDelegate(
        IntPtr hSimConnect,
        uint requestId,
        [MarshalAs(UnmanagedType.LPStr)] string szState);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int AddToDataDefinitionDelegate(
        IntPtr hSimConnect,
        uint defineId,
        [MarshalAs(UnmanagedType.LPStr)] string datumName,
        [MarshalAs(UnmanagedType.LPStr)] string? unitsName,
        uint datumType,
        float fEpsilon,
        uint datumId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int RequestDataOnSimObjectDelegate(
        IntPtr hSimConnect,
        uint requestId,
        uint defineId,
        uint objectId,
        uint period,
        uint flags,
        uint origin,
        uint interval,
        uint limit);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SubscribeToFlowEventDelegate(IntPtr hSimConnect);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UnsubscribeToFlowEventDelegate(IntPtr hSimConnect);

    private IntPtr _handle;
    private readonly OpenDelegate _open;
    private readonly CloseDelegate _close;
    private readonly GetNextDispatchDelegate _getNextDispatch;
    private readonly SubscribeToSystemEventDelegate _subscribeSystemEvent;
    private readonly UnsubscribeFromSystemEventDelegate _unsubscribeSystemEvent;
    private readonly RequestSystemStateDelegate _requestSystemState;
    private readonly AddToDataDefinitionDelegate _addToDataDefinition;
    private readonly RequestDataOnSimObjectDelegate _requestDataOnSimObject;
    private readonly SubscribeToFlowEventDelegate? _subscribeFlowEvent;
    private readonly UnsubscribeToFlowEventDelegate? _unsubscribeFlowEvent;

    public SimConnectLibraryInfo LibraryInfo { get; }

    private SimConnectNative(IntPtr handle, SimConnectLibraryInfo info)
    {
        _handle = handle;
        LibraryInfo = info;

        _open = GetRequired<OpenDelegate>("SimConnect_Open");
        _close = GetRequired<CloseDelegate>("SimConnect_Close");
        _getNextDispatch = GetRequired<GetNextDispatchDelegate>("SimConnect_GetNextDispatch");
        _subscribeSystemEvent = GetRequired<SubscribeToSystemEventDelegate>("SimConnect_SubscribeToSystemEvent");
        _unsubscribeSystemEvent = GetRequired<UnsubscribeFromSystemEventDelegate>("SimConnect_UnsubscribeFromSystemEvent");
        _requestSystemState = GetRequired<RequestSystemStateDelegate>("SimConnect_RequestSystemState");
        _addToDataDefinition = GetRequired<AddToDataDefinitionDelegate>("SimConnect_AddToDataDefinition");
        _requestDataOnSimObject = GetRequired<RequestDataOnSimObjectDelegate>("SimConnect_RequestDataOnSimObject");

        _subscribeFlowEvent = GetOptional<SubscribeToFlowEventDelegate>("SimConnect_SubscribeToFlowEvent");
        _unsubscribeFlowEvent = GetOptional<UnsubscribeToFlowEventDelegate>("SimConnect_UnsubscribeToFlowEvent");
    }

    public static IReadOnlyList<string> BuildCandidatePaths(string? explicitDllPath = null, string? appBaseDir = null, bool allowLegacyFallback = true)
    {
        var list = new List<string>();
        void AddIfNotBlank(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && !list.Contains(p, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(p);
            }
        }

        AddIfNotBlank(explicitDllPath);
        AddIfNotBlank(Environment.GetEnvironmentVariable("MSFS2024_SIMCONNECT_DLL"));

        string? sdkRoot = Environment.GetEnvironmentVariable("MSFS2024_SDK");
        if (!string.IsNullOrWhiteSpace(sdkRoot))
        {
            AddIfNotBlank(Path.Combine(sdkRoot, "SimConnect SDK", "lib", "SimConnect.dll"));
        }

        foreach (string drive in new[] { "C:", "D:", "E:" })
        {
            AddIfNotBlank(Path.Combine(drive + "\\", "MSFS 2024 SDK", "SimConnect SDK", "lib", "SimConnect.dll"));
        }

        string baseDir = appBaseDir ?? AppContext.BaseDirectory;
        AddIfNotBlank(Path.Combine(baseDir, "SimConnect.dll"));

        if (allowLegacyFallback)
        {
            foreach (string drive in new[] { "C:", "D:", "E:" })
            {
                AddIfNotBlank(Path.Combine(drive + "\\", "MSFS SDK", "SimConnect SDK", "lib", "SimConnect.dll"));
            }
        }

        return list;
    }

    public static SimConnectNative Load(string? explicitDllPath = null, bool allowLegacyFallback = true)
    {
        var tried = new List<string>();
        foreach (string candidate in BuildCandidatePaths(explicitDllPath, allowLegacyFallback: allowLegacyFallback))
        {
            tried.Add(candidate);
            if (!File.Exists(candidate))
            {
                continue;
            }
            if (NativeLibrary.TryLoad(candidate, out IntPtr handle))
            {
                bool hasFlow = NativeLibrary.TryGetExport(handle, "SimConnect_SubscribeToFlowEvent", out _);
                bool isOfficial = candidate.Contains("MSFS 2024 SDK", StringComparison.OrdinalIgnoreCase);
                return new SimConnectNative(handle, new SimConnectLibraryInfo(candidate, isOfficial, hasFlow));
            }
        }

        throw new DllNotFoundException(
            "Could not load a 64-bit SimConnect.dll. Install MSFS 2024 SDK Core (C:\\MSFS 2024 SDK\\SimConnect SDK\\lib\\SimConnect.dll) or pass --dll <path>. Checked: " +
            string.Join("; ", tried));
    }

    private T GetRequired<T>(string exportName) where T : Delegate
    {
        if (!NativeLibrary.TryGetExport(_handle, exportName, out IntPtr addr))
        {
            throw new EntryPointNotFoundException($"Missing required export '{exportName}' in '{LibraryInfo.LoadedPath}'.");
        }
        return Marshal.GetDelegateForFunctionPointer<T>(addr);
    }

    private T? GetOptional<T>(string exportName) where T : Delegate
    {
        if (!NativeLibrary.TryGetExport(_handle, exportName, out IntPtr addr))
        {
            return null;
        }
        return Marshal.GetDelegateForFunctionPointer<T>(addr);
    }

    public int Open(out IntPtr hSimConnect, string appName, IntPtr hWnd = default, uint userEvent = 0, IntPtr hEventHandle = default, uint configIndex = 0)
        => _open(out hSimConnect, appName, hWnd, userEvent, hEventHandle, configIndex);

    public int Close(IntPtr hSimConnect) => _close(hSimConnect);

    public int GetNextDispatch(IntPtr hSimConnect, out IntPtr ppData, out uint pcbData)
        => _getNextDispatch(hSimConnect, out ppData, out pcbData);

    public int SubscribeToSystemEvent(IntPtr hSimConnect, ProbeSystemEventId eventId, string systemEventName)
        => _subscribeSystemEvent(hSimConnect, (uint)eventId, systemEventName);

    public int UnsubscribeFromSystemEvent(IntPtr hSimConnect, ProbeSystemEventId eventId)
        => _unsubscribeSystemEvent(hSimConnect, (uint)eventId);

    public int RequestSystemState(IntPtr hSimConnect, ProbeSystemStateRequestId requestId, string stateName)
        => _requestSystemState(hSimConnect, (uint)requestId, stateName);

    public int AddToDataDefinition(IntPtr hSimConnect, uint defineId, string datumName, string? unitsName, SimConnectDataType datumType, float epsilon = 0.0f)
        => _addToDataDefinition(hSimConnect, defineId, datumName, unitsName, (uint)datumType, epsilon, SimConnectConstants.Unused);

    public int RequestDataOnSimObject(
        IntPtr hSimConnect,
        uint requestId,
        uint defineId,
        uint objectId,
        SimConnectPeriod period,
        SimConnectDataRequestFlag flags,
        uint origin = 0,
        uint interval = 0,
        uint limit = 0)
        => _requestDataOnSimObject(hSimConnect, requestId, defineId, objectId, (uint)period, (uint)flags, origin, interval, limit);

    public bool TrySubscribeToFlowEvent(IntPtr hSimConnect, out int hresult)
    {
        if (_subscribeFlowEvent is null)
        {
            hresult = unchecked((int)0x80004001); // E_NOTIMPL
            return false;
        }
        hresult = _subscribeFlowEvent(hSimConnect);
        return hresult >= 0;
    }

    public bool TryUnsubscribeToFlowEvent(IntPtr hSimConnect, out int hresult)
    {
        if (_unsubscribeFlowEvent is null)
        {
            hresult = unchecked((int)0x80004001);
            return false;
        }
        hresult = _unsubscribeFlowEvent(hSimConnect);
        return hresult >= 0;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            NativeLibrary.Free(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
