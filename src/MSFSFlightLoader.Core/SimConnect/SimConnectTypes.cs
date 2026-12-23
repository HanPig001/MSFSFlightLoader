using System.Runtime.InteropServices;

namespace MSFSFlightLoader.Core.SimConnect;

public enum SimConnectRecvId : uint
{
    Null = 0,
    Exception = 1,
    Open = 2,
    Quit = 3,
    Event = 4,
    EventObjectAddRemove = 5,
    EventFilename = 6,
    EventFrame = 7,
    SimObjectData = 8,
    SimObjectDataByType = 9,
    WeatherObservation = 10,
    CloudState = 11,
    AssignedObjectId = 12,
    ReservedKey = 13,
    CustomAction = 14,
    SystemState = 15,
    ClientData = 16,
    EventWeatherMode = 17,
    AirportList = 18,
    VorList = 19,
    NdbList = 20,
    WaypointList = 21,
    EventMultiplayerServerStarted = 22,
    EventMultiplayerClientStarted = 23,
    EventMultiplayerSessionEnded = 24,
    EventRaceEnd = 25,
    EventRaceLap = 26,
    EventEx1 = 27,
    FacilityData = 28,
    FacilityDataEnd = 29,
    FacilityMinimalList = 30,
    JetwayData = 31,
    ControllersList = 32,
    ActionCallback = 33,
    EnumerateInputEvents = 34,
    GetInputEvent = 35,
    SubscribeInputEvent = 36,
    EnumerateInputEventParams = 37,
    EnumerateSimObjectAndLiveryList = 38,
    FlowEvent = 39,
    CameraData = 40,
    CameraStatus = 41,
    CameraDefinitionList = 42,
    CommBus = 43,
    CameraWorldLocker = 44
}

/// <summary>
/// MSFS 2024 SIMCONNECT_FLOW_EVENT enumeration (SimConnect.h).
/// </summary>
public enum SimConnectFlowEvent : uint
{
    None = 0,
    FltLoad = 1,
    FltLoaded = 2,
    TeleportStart = 3,
    TeleportDone = 4,
    BackOnTrackStart = 5,
    BackOnTrackDone = 6,
    SkipStart = 7,
    SkipDone = 8,
    BackToMainMenu = 9,
    RtcStart = 10,
    RtcEnd = 11,
    ReplayStart = 12,
    ReplayEnd = 13,
    FlightStart = 14,
    FlightEnd = 15,
    PlaneCrash = 16
}

public enum SimConnectDataType : uint
{
    Invalid = 0,
    Int32 = 1,
    Int64 = 2,
    Float32 = 3,
    Float64 = 4,
    String8 = 5,
    String32 = 6,
    String64 = 7,
    String128 = 8,
    String256 = 9,
    String260 = 10,
    StringV = 11
}

public enum SimConnectPeriod : uint
{
    Never = 0,
    Once = 1,
    VisualFrame = 2,
    SimFrame = 3,
    Second = 4
}

[Flags]
public enum SimConnectDataRequestFlag : uint
{
    Default = 0x00000000,
    Changed = 0x00000001,
    Tagged = 0x00000002
}

public enum ProbeSystemEventId : uint
{
    FlightLoaded = 1001,
    AircraftLoaded = 1002,
    Sim = 1003,
    View = 1004,
    SimStart = 1005,
    SimStop = 1006,
    PauseEx1 = 1007,
    OneSec = 1008
}

public enum ProbeSystemStateRequestId : uint
{
    FlightLoaded = 2001,
    AircraftLoaded = 2002,
    Sim = 2003
}

public static class SimConnectConstants
{
    public const uint Unused = 0xFFFFFFFF;
    public const uint ObjectIdUser = 0;
    public const uint TelemetryDefineId = 1;
    public const uint TelemetryRequestId = 1;
    public const int SimObjectDataPayloadOffset = 40;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecv
{
    public uint DwSize;
    public uint DwVersion;
    public uint DwID;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvException
{
    public SimConnectRecv Header;
    public uint DwException;
    public uint DwSendID;
    public uint DwIndex;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvOpen
{
    public SimConnectRecv Header;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
    public byte[] SzApplicationName;
    public uint DwApplicationVersionMajor;
    public uint DwApplicationVersionMinor;
    public uint DwApplicationBuildMajor;
    public uint DwApplicationBuildMinor;
    public uint DwSimConnectVersionMajor;
    public uint DwSimConnectVersionMinor;
    public uint DwSimConnectBuildMajor;
    public uint DwSimConnectBuildMinor;
    public uint DwReserved1;
    public uint DwReserved2;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvEvent
{
    public SimConnectRecv Header;
    public uint UGroupID;
    public uint UEventID;
    public uint DwData;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvEventFilename
{
    public SimConnectRecvEvent Event;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)]
    public byte[] SzFileName;
    public uint DwFlags;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvSystemState
{
    public SimConnectRecv Header;
    public uint DwRequestID;
    public uint DwInteger;
    public float FFloat;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)]
    public byte[] SzString;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvSimObjectDataHeader
{
    public SimConnectRecv Header;
    public uint DwRequestID;
    public uint DwObjectID;
    public uint DwDefineID;
    public uint DwFlags;
    public uint DwEntryNumber;
    public uint DwOutOf;
    public uint DwDefineCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SimConnectRecvFlowEvent
{
    public SimConnectRecv Header;
    public uint FlowEvent;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
    public byte[] FltPath;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct FlightTelemetryWire
{
    public double CameraState;
    public double SimulationTime;
    public double AbsoluteTime;
    public int SimDisabled;
    public int SimOnGround;
    public double PlaneLatitude;
    public double PlaneLongitude;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
    public byte[] Title;
}

public sealed record SimOpenInfo(
    string ApplicationName,
    Version ApplicationVersion,
    Version ApplicationBuild,
    Version SimConnectVersion,
    Version SimConnectBuild);

public sealed record SimTelemetrySnapshot(
    DateTimeOffset TimestampUtc,
    int CameraState,
    double SimulationTime,
    double AbsoluteTime,
    bool SimDisabled,
    bool SimOnGround,
    double PlaneLatitude,
    double PlaneLongitude,
    string AircraftTitle);

public sealed record SimMonitorEvent(
    DateTimeOffset TimestampUtc,
    string Category,
    string Name,
    string Details);
