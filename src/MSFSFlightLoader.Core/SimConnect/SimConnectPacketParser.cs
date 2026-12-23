using System.Buffers.Binary;
using System.Text;

namespace MSFSFlightLoader.Core.SimConnect;

/// <summary>
/// Pure-managed wire parser for SimConnect dispatch buffers (independent of native DLL for testability).
/// </summary>
public static class SimConnectPacketParser
{
    public static string ReadNullTerminatedAscii(ReadOnlySpan<byte> bytes)
    {
        int zero = bytes.IndexOf((byte)0);
        ReadOnlySpan<byte> slice = zero >= 0 ? bytes[..zero] : bytes;
        return Encoding.UTF8.GetString(slice).Trim();
    }

    public static SimConnectRecv ReadHeader(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 12)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV: {buffer.Length}", nameof(buffer));
        }
        return new SimConnectRecv
        {
            DwSize = BinaryPrimitives.ReadUInt32LittleEndian(buffer[0..4]),
            DwVersion = BinaryPrimitives.ReadUInt32LittleEndian(buffer[4..8]),
            DwID = BinaryPrimitives.ReadUInt32LittleEndian(buffer[8..12])
        };
    }

    public static SimOpenInfo ParseOpen(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 308)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_OPEN: {buffer.Length}", nameof(buffer));
        }
        string appName = ReadNullTerminatedAscii(buffer[12..268]);
        uint appMaj = BinaryPrimitives.ReadUInt32LittleEndian(buffer[268..272]);
        uint appMin = BinaryPrimitives.ReadUInt32LittleEndian(buffer[272..276]);
        uint appBldMaj = BinaryPrimitives.ReadUInt32LittleEndian(buffer[276..280]);
        uint appBldMin = BinaryPrimitives.ReadUInt32LittleEndian(buffer[280..284]);
        uint scMaj = BinaryPrimitives.ReadUInt32LittleEndian(buffer[284..288]);
        uint scMin = BinaryPrimitives.ReadUInt32LittleEndian(buffer[288..292]);
        uint scBldMaj = BinaryPrimitives.ReadUInt32LittleEndian(buffer[292..296]);
        uint scBldMin = BinaryPrimitives.ReadUInt32LittleEndian(buffer[296..300]);
        return new SimOpenInfo(
            appName,
            new Version((int)appMaj, (int)appMin),
            new Version((int)appBldMaj, (int)appBldMin),
            new Version((int)scMaj, (int)scMin),
            new Version((int)scBldMaj, (int)scBldMin));
    }

    public static (uint ExceptionCode, uint SendId, uint Index) ParseException(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 24)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_EXCEPTION: {buffer.Length}", nameof(buffer));
        }
        return (
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]),
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]),
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[20..24]));
    }

    public static (uint GroupId, uint EventId, uint Data) ParseEvent(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 24)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_EVENT: {buffer.Length}", nameof(buffer));
        }
        return (
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]),
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]),
            BinaryPrimitives.ReadUInt32LittleEndian(buffer[20..24]));
    }

    public static (uint GroupId, uint EventId, uint Data, string FileName, uint Flags) ParseEventFilename(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 288)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_EVENT_FILENAME: {buffer.Length}", nameof(buffer));
        }
        uint groupId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]);
        uint eventId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]);
        uint data = BinaryPrimitives.ReadUInt32LittleEndian(buffer[20..24]);
        string fileName = ReadNullTerminatedAscii(buffer[24..284]);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(buffer[284..288]);
        return (groupId, eventId, data, fileName, flags);
    }

    public static (uint RequestId, uint IntegerValue, float FloatValue, string StringValue) ParseSystemState(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 284)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_SYSTEM_STATE: {buffer.Length}", nameof(buffer));
        }
        uint reqId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]);
        uint intVal = BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]);
        float fltVal = BinaryPrimitives.ReadSingleLittleEndian(buffer[20..24]);
        string strVal = ReadNullTerminatedAscii(buffer[24..284]);
        return (reqId, intVal, fltVal, strVal);
    }

    public static (SimConnectFlowEvent FlowEvent, string FltPath) ParseFlowEvent(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 272)
        {
            throw new ArgumentException($"Buffer too small for SIMCONNECT_RECV_FLOW_EVENT: {buffer.Length}", nameof(buffer));
        }
        var flowEvent = (SimConnectFlowEvent)BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]);
        string fltPath = ReadNullTerminatedAscii(buffer[16..272]);
        return (flowEvent, fltPath);
    }

    public static (uint RequestId, uint ObjectId, uint DefineId, SimTelemetrySnapshot Snapshot) ParseTelemetrySimObjectData(
        ReadOnlySpan<byte> buffer,
        DateTimeOffset timestampUtc)
    {
        const int payloadSize = 304;
        const int minTotal = SimConnectConstants.SimObjectDataPayloadOffset + payloadSize;
        if (buffer.Length < minTotal)
        {
            throw new ArgumentException($"Buffer too small for telemetry SIMOBJECT_DATA: {buffer.Length} < {minTotal}", nameof(buffer));
        }
        uint reqId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[12..16]);
        uint objId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]);
        uint defId = BinaryPrimitives.ReadUInt32LittleEndian(buffer[20..24]);

        ReadOnlySpan<byte> p = buffer[SimConnectConstants.SimObjectDataPayloadOffset..minTotal];
        double cameraState = BinaryPrimitives.ReadDoubleLittleEndian(p[0..8]);
        double simTime = BinaryPrimitives.ReadDoubleLittleEndian(p[8..16]);
        double absTime = BinaryPrimitives.ReadDoubleLittleEndian(p[16..24]);
        int simDisabled = BinaryPrimitives.ReadInt32LittleEndian(p[24..28]);
        int simOnGround = BinaryPrimitives.ReadInt32LittleEndian(p[28..32]);
        double lat = BinaryPrimitives.ReadDoubleLittleEndian(p[32..40]);
        double lon = BinaryPrimitives.ReadDoubleLittleEndian(p[40..48]);
        string title = ReadNullTerminatedAscii(p[48..304]);

        var snap = new SimTelemetrySnapshot(
            timestampUtc,
            (int)Math.Round(cameraState),
            simTime,
            absTime,
            simDisabled != 0,
            simOnGround != 0,
            lat,
            lon,
            title);
        return (reqId, objId, defId, snap);
    }
}
