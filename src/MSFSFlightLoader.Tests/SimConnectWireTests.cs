using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using MSFSFlightLoader.Core.SimConnect;
using Xunit;

namespace MSFSFlightLoader.Tests;

public sealed class SimConnectWireTests
{
    [Fact]
    public void WireStructSizes_MatchMsfs2024SimConnectH()
    {
        Assert.Equal(12, Marshal.SizeOf<SimConnectRecv>());
        Assert.Equal(24, Marshal.SizeOf<SimConnectRecvException>());
        Assert.Equal(308, Marshal.SizeOf<SimConnectRecvOpen>());
        Assert.Equal(24, Marshal.SizeOf<SimConnectRecvEvent>());
        Assert.Equal(288, Marshal.SizeOf<SimConnectRecvEventFilename>());
        Assert.Equal(284, Marshal.SizeOf<SimConnectRecvSystemState>());
        Assert.Equal(40, Marshal.SizeOf<SimConnectRecvSimObjectDataHeader>());
        Assert.Equal(272, Marshal.SizeOf<SimConnectRecvFlowEvent>());
        Assert.Equal(304, Marshal.SizeOf<FlightTelemetryWire>());
    }

    [Fact]
    public void ParseOpen_ReadsApplicationAndSimConnectVersions()
    {
        byte[] buf = new byte[308];
        WriteHeader(buf, SimConnectRecvId.Open);
        WriteAscii(buf.AsSpan(12, 256), "KittyHawk");
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(268), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(272), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(276), 282174);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(280), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(284), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(288), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(292), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(296), 0);

        var open = SimConnectPacketParser.ParseOpen(buf);
        Assert.Equal("KittyHawk", open.ApplicationName);
        Assert.Equal(new Version(12, 1), open.ApplicationVersion);
        Assert.Equal(new Version(12, 1), open.SimConnectVersion);
    }

    [Fact]
    public void ParseEventFilename_ReadsFlightLoadedPathAndFlags()
    {
        byte[] buf = new byte[288];
        WriteHeader(buf, SimConnectRecvId.EventFilename);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(16), (uint)ProbeSystemEventId.FlightLoaded);
        WriteAscii(buf.AsSpan(24, 260), @"flights\other\MainMenu.FLT");
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(284), 0x01);

        var (_, evId, _, fileName, flags) = SimConnectPacketParser.ParseEventFilename(buf);
        Assert.Equal((uint)ProbeSystemEventId.FlightLoaded, evId);
        Assert.Equal(@"flights\other\MainMenu.FLT", fileName);
        Assert.Equal(1u, flags);
    }

    [Fact]
    public void ParseFlowEvent_ReadsMsfs2024FlowEnumAndFltPath()
    {
        byte[] buf = new byte[272];
        WriteHeader(buf, SimConnectRecvId.FlowEvent);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(12), (uint)SimConnectFlowEvent.FltLoad);
        WriteAscii(buf.AsSpan(16, 256), @"Missions\Asobo\FreeFlights\FreeFlight_Apron\FreeFlight_Apron.FLT");

        var (flow, path) = SimConnectPacketParser.ParseFlowEvent(buf);
        Assert.Equal(SimConnectFlowEvent.FltLoad, flow);
        Assert.Equal(@"Missions\Asobo\FreeFlights\FreeFlight_Apron\FreeFlight_Apron.FLT", path);
    }

    [Fact]
    public void ParseTelemetrySimObjectData_ReadsPackedFieldsAtOffset40()
    {
        byte[] buf = new byte[SimConnectConstants.SimObjectDataPayloadOffset + 304];
        WriteHeader(buf, SimConnectRecvId.SimObjectData);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(12), SimConnectConstants.TelemetryRequestId);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(16), SimConnectConstants.ObjectIdUser);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(20), SimConnectConstants.TelemetryDefineId);

        Span<byte> p = buf.AsSpan(SimConnectConstants.SimObjectDataPayloadOffset);
        BinaryPrimitives.WriteDoubleLittleEndian(p[0..8], 2.0);
        BinaryPrimitives.WriteDoubleLittleEndian(p[8..16], 123.456);
        BinaryPrimitives.WriteDoubleLittleEndian(p[16..24], 987654.321);
        BinaryPrimitives.WriteInt32LittleEndian(p[24..28], 0);
        BinaryPrimitives.WriteInt32LittleEndian(p[28..32], 1);
        BinaryPrimitives.WriteDoubleLittleEndian(p[32..40], 31.1434);
        BinaryPrimitives.WriteDoubleLittleEndian(p[40..48], 121.8052);
        WriteAscii(p[48..304], "Airbus A350-900");

        var now = DateTimeOffset.UtcNow;
        var (reqId, _, _, snap) = SimConnectPacketParser.ParseTelemetrySimObjectData(buf, now);
        Assert.Equal(SimConnectConstants.TelemetryRequestId, reqId);
        Assert.Equal(2, snap.CameraState);
        Assert.Equal(123.456, snap.SimulationTime, 3);
        Assert.False(snap.SimDisabled);
        Assert.True(snap.SimOnGround);
        Assert.Equal(31.1434, snap.PlaneLatitude, 4);
        Assert.Equal(121.8052, snap.PlaneLongitude, 4);
        Assert.Equal("Airbus A350-900", snap.AircraftTitle);
    }

    [Fact]
    public void CandidatePaths_PrioritizeOfficialMsfs2024SdkOverLegacyFallback()
    {
        var paths = SimConnectNative.BuildCandidatePaths(explicitDllPath: null, appBaseDir: @"C:\Temp\App", allowLegacyFallback: true);
        int idxSdk = -1;
        int idxLegacy = -1;
        for (int i = 0; i < paths.Count; i++)
        {
            if (paths[i].Contains("MSFS 2024 SDK", StringComparison.OrdinalIgnoreCase) && idxSdk < 0)
            {
                idxSdk = i;
            }
            if (paths[i].Contains("MSFS SDK", StringComparison.OrdinalIgnoreCase) && idxLegacy < 0)
            {
                idxLegacy = i;
            }
        }
        Assert.True(idxSdk >= 0);
        Assert.True(idxLegacy > idxSdk);
    }

    private static void WriteHeader(byte[] buf, SimConnectRecvId id)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), (uint)buf.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(8), (uint)id);
    }

    private static void WriteAscii(Span<byte> dest, string text)
    {
        dest.Clear();
        Encoding.UTF8.GetBytes(text, dest);
    }
}
