using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>What a request did to the DCU beyond its answer.</summary>
internal enum GoldcardEffect
{
    None,

    /// <summary>The DCU answers, then restarts: it hangs up and dials again.</summary>
    Reboot,
}

/// <summary>
/// The objects of the vendor document that <see cref="SimulatedMeterServer"/> does not have: meter list, topology, settings,
/// stored rows, log upload, image and reboot. Written from the document's bytes, because class 49 and methods 129 and 139 are
/// not in the server's model. It lives as long as the DCU, across connections, and serves one request at a time.
/// Where the document is silent, this is the simulator's choice and says nothing about a real DCU.
/// </summary>
internal sealed class GoldcardObjects(IReadOnlyList<string> meters, GoldcardRecord record, TimeProvider time)
{
    private const byte GetRequest = 0xC0;
    private const byte SetRequest = 0xC1;
    private const byte ActionRequest = 0xC3;
    private const byte GetResponse = 0xC4;
    private const byte SetResponse = 0xC5;
    private const byte ActionResponse = 0xC7;
    private const byte Normal = 0x01;

    // The service, its form and the invoke id; the class, the OBIS code and the attribute or method; whether something follows.
    private const int DescriptorStart = 3;
    private const int ObjectLength = 8;
    private const int DataStart = 13;

    private const byte Success = 0;
    private const byte ReadWriteDenied = 3;
    private const byte ObjectUndefined = 4;
    private const byte TypeUnmatched = 12;
    private const byte TemporaryFailure = 2;

    private const byte ArrayTag = 0x01;
    private const byte StructureTag = 0x02;
    private const byte DoubleLongUnsignedTag = 0x06;
    private const byte OctetStringTag = 0x09;
    private const byte VisibleStringTag = 0x0A;
    private const byte Utf8StringTag = 0x0C;
    private const byte UnsignedTag = 0x11;
    private const byte LongUnsignedTag = 0x12;
    private const byte EnumTag = 0x16;

    private const string MeterListObject = "00010000603601FF";
    private const string TopologyObject = "000100016001BBFF";
    private const string Commands = "00010000603200FF";
    private const string Log = "00310000190800FF";
    private const string Image = "001200802C0000FF";
    private const string ImageTargets = "00120000190800FF";
    private const string BufferClass = "0007";

    private const byte DeleteMethod = 0x81;
    private const byte RebootMethod = 0x8B;
    private const byte MeterSelector = 3;

    private const byte NotInitiated = 0;
    private const byte Initiated = 1;
    private const byte Verified = 3;
    private const byte Activated = 6;

    // Few enough rows for one answer of 1024 bytes.
    private const int StoredRows = 12;
    private const int DateTimeLength = 12;

    // The document's own answer: three nodes, the third behind the second, no position known.
    private static readonly byte[] topology = Convert.FromHexString(
        "0103"
        + "02080A0B39323130303031363132371202000A08313030303033373011C0110117FFFFFFFF17FFFFFFFF1100"
        + "02080A0B39323130303031363133351203000A08313030303033373011B5110117FFFFFFFF17FFFFFFFF1100"
        + "02080A0B39323130303032333437391204000A0B393231303030313631333511CE110117FFFFFFFF17FFFFFFFF1100");

    private readonly Dictionary<string, byte[]> settings = new(StringComparer.Ordinal)
    {
        ["00010000603215FF02"] = Text(VisibleStringTag, "0.0.0.0"),
        ["00010000603216FF02"] = LongUnsigned(4059),
        ["00010000603217FF02"] = Text(VisibleStringTag, "127.0.0.1"),
        ["00010000603218FF02"] = LongUnsigned(4059),
        ["00010000603219FF02"] = Text(VisibleStringTag, "internet"),
        ["0001000060321DFF02"] = Text(VisibleStringTag, "user"),
        ["0001000060321EFF02"] = Text(VisibleStringTag, "password"),
        ["00010000603225FF02"] = Text(Utf8StringTag, "60"),
        [Log + "06"] = Text(VisibleStringTag, "http://127.0.0.1:8080"),
        ["00010080603C00FF02"] = [StructureTag, 4, EnumTag, 1, DoubleLongUnsignedTag, 0, 0, 0, 0, OctetStringTag, 0, VisibleStringTag, 0],
        [ImageTargets + "03"] = [ArrayTag, 0],
        [ImageTargets + "04"] = [ArrayTag, 0],
    };

    // The numbers in order, and each meter's row as it was written.
    private readonly List<(string Number, byte[] Row)> archive = [.. meters.Select(number => (number, NewRow(number)))];

    private byte imageStatus = NotInitiated;
    private byte[] imageVersion = [];
    private byte[] imageSize = [];

    /// <summary>
    /// The answer to a request for one of these objects. False for any other request, a block transfer included, which the
    /// caller then gives to <see cref="SimulatedMeterServer"/>.
    /// </summary>
    /// <param name="apdu">The request, without its wrapper header.</param>
    public bool TryAnswer(ReadOnlySpan<byte> apdu, out byte[] answer, out GoldcardEffect effect)
    {
        (answer, effect) = ([], GoldcardEffect.None);
        if (apdu.Length < DataStart || apdu[1] != Normal || apdu[0] is not (GetRequest or SetRequest or ActionRequest))
        {
            return false;
        }

        string target = Convert.ToHexString(apdu.Slice(DescriptorStart, ObjectLength));
        byte index = apdu[DescriptorStart + ObjectLength];
        bool hasMore = apdu[DataStart - 1] != 0;
        ReadOnlySpan<byte> rest = apdu[DataStart..];
        byte invokeId = apdu[2];

        switch (apdu[0])
        {
            case GetRequest when Get(target, index, hasMore, rest) is { } got:
                answer = got.Data is { } data ? [GetResponse, Normal, invokeId, 0, .. data] : [GetResponse, Normal, invokeId, 1, got.Error];
                return true;
            case SetRequest when !hasMore && Set(target, index, rest) is { } result:
                answer = [SetResponse, Normal, invokeId, result];
                return true;
            case ActionRequest when Run(target, index, hasMore ? rest : [], out effect) is { } result:
                // The document's answer to a delete ends at the result; the one to an upload says that no data follows.
                answer = target == Commands && index == DeleteMethod
                    ? [ActionResponse, Normal, invokeId, result]
                    : [ActionResponse, Normal, invokeId, result, 0];
                return true;
            default:
                return false;
        }
    }

    // Null for an object that is not here.
    private (byte[]? Data, byte Error)? Get(string target, byte index, bool hasSelection, ReadOnlySpan<byte> selection)
    {
        if (target.StartsWith(BufferClass, StringComparison.Ordinal) && index == 2 && Buffer(target) is { } rowsOf)
        {
            return hasSelection && Query.TryRead(selection, out Query query) ? (Rows(rowsOf, query), Success) : ((byte[]?)null, ReadWriteDenied);
        }

        byte[]? value = (target, index) switch
        {
            (MeterListObject, 2) => List([.. archive.Select(meter => meter.Row)]),
            (TopologyObject, 2) => topology,
            (Image, 2) => [DoubleLongUnsignedTag, 0, 0, 4, 0],
            (Image, 3) => [0x04, 0],
            (Image, 5) => [0x03, 1],
            (Image, 6) => [EnumTag, imageStatus],
            (Image, 7) => imageStatus is Verified or Activated ? List([[StructureTag, 3, .. imageSize, .. imageVersion, OctetStringTag, 0]]) : List([]),
            _ => settings.GetValueOrDefault(Key(target, index)),
        };
        return value is null ? null : (value, Success);
    }

    private byte? Set(string target, byte index, ReadOnlySpan<byte> value)
    {
        if (target == MeterListObject && index == 2)
        {
            return SetMeters(value);
        }

        string key = Key(target, index);
        if (!settings.TryGetValue(key, out byte[]? old))
        {
            return null;
        }

        if (End(value, 0) != value.Length || value[0] != old[0])
        {
            return TypeUnmatched;
        }

        settings[key] = value.ToArray();
        return Success;
    }

    // Adds a meter or puts its new row in place of the old one, all of them or none.
    private byte SetMeters(ReadOnlySpan<byte> value)
    {
        var rows = new List<(string Number, byte[] Row)>();
        if (End(value, 0) != value.Length || value[0] != ArrayTag)
        {
            return TypeUnmatched;
        }

        foreach (byte[] row in Items(value))
        {
            if (row[0] != StructureTag || Items(row) is not { Count: 5 } parts || parts[0][0] != OctetStringTag || parts[1][0] != DoubleLongUnsignedTag
                || parts[2][0] != EnumTag || parts[3][0] != EnumTag || !IsSignIn(parts[3][1], parts[4]))
            {
                return TypeUnmatched;
            }

            rows.Add((TextOf(parts[0]), row));
        }

        foreach ((string number, byte[] row) in rows)
        {
            int at = archive.FindIndex(meter => meter.Number == number);
            if (at < 0)
            {
                archive.Add((number, row));
            }
            else
            {
                archive[at] = (number, row);
            }
        }

        return Success;
    }

    // None has an empty array, a password is an octet string, keys are an array.
    private static bool IsSignIn(byte kind, byte[] secret) => kind switch
    {
        0 => secret is [ArrayTag, 0],
        1 => secret[0] == OctetStringTag,
        2 => secret[0] == ArrayTag && secret[1] > 0,
        _ => false,
    };

    private byte? Run(string target, byte method, ReadOnlySpan<byte> parameter, out GoldcardEffect effect)
    {
        effect = GoldcardEffect.None;
        switch (target)
        {
            case Commands when method == DeleteMethod:
                return Delete(parameter);
            case Commands when method == RebootMethod:
                record.Rebooted();
                effect = GoldcardEffect.Reboot;
                return Success;
            case Commands:
                return ObjectUndefined;
            case Log when method == 1:
                if (parameter is not [UnsignedTag, >= 1 and <= 15 or byte.MaxValue])
                {
                    return TypeUnmatched;
                }

                record.LogUploaded(parameter[1]);
                return Success;
            case Image:
                return RunImage(method, parameter);
            default:
                return null;
        }
    }

    private byte Delete(ReadOnlySpan<byte> parameter)
    {
        // The document says array, and its bytes are a structure.
        if (parameter.IsEmpty || End(parameter, 0) != parameter.Length || parameter[0] != StructureTag || Items(parameter) is not { Count: > 0 } items
            || items.Exists(item => item[0] != VisibleStringTag))
        {
            return TypeUnmatched;
        }

        string[] numbers = [.. items.Select(TextOf)];
        if (numbers.Except(archive.Select(meter => meter.Number), StringComparer.Ordinal).Any())
        {
            return ObjectUndefined;
        }

        archive.RemoveAll(meter => numbers.Contains(meter.Number, StringComparer.Ordinal));
        return Success;
    }

    private byte RunImage(byte method, ReadOnlySpan<byte> parameter)
    {
        switch (method)
        {
            case 1:
                if (parameter.IsEmpty || End(parameter, 0) != parameter.Length || parameter[0] != StructureTag
                    || Items(parameter) is not [[OctetStringTag, ..] version, [DoubleLongUnsignedTag, ..] size])
                {
                    return TypeUnmatched;
                }

                (imageVersion, imageSize, imageStatus) = (version, size, Initiated);
                return Success;

            // No block is needed.
            case 3 when imageStatus is Initiated:
                imageStatus = Verified;
                return Success;
            case 4 when imageStatus is Verified:
                imageStatus = Activated;
                return Success;
            case 3 or 4:
                return TemporaryFailure;
            default:
                return ReadWriteDenied;
        }
    }

    /// <summary>What a stored buffer holds: when each row was stored, newest first, and the values after its time. A reading holds its time and values in a structure of their own, an event does not.</summary>
    private sealed record StoredBuffer(Func<DateTime, int, DateTime> StoredAt, byte[] Values, bool IsEvents = false);

    private static StoredBuffer? Buffer(string target)
    {
        // Four floats of 0, as in the document's rows.
        byte[] readings = Convert.FromHexString("1700000000170000000017000000001700000000");
        return target[4..] switch
        {
            "0100630100FF" or "0100630200FF" or "0100630101FF" or "0100630102FF" or "0100630103FF"
                => new StoredBuffer((now, i) => now.Date.AddHours(now.Hour / 4 * 4 - 4 * i), readings),
            "0000620100FF" => new StoredBuffer((now, i) => new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(-i), readings),
            "0000636200FF" or "0000636201FF" or "0000636202FF" or "0000636204FF"
                => new StoredBuffer((now, i) => now.Date.AddHours(9 - 6 * i), [DoubleLongUnsignedTag, 0, 0, 0, 0x55], IsEvents: true),
            _ => null,
        };
    }

    private byte[] Rows(StoredBuffer buffer, Query query)
    {
        DateTime now = time.GetUtcNow().DateTime;
        var rows = new List<byte[]>();
        foreach (string number in meters.Where(number => string.CompareOrdinal(number, query.FirstMeter) >= 0 && string.CompareOrdinal(number, query.LastMeter) <= 0))
        {
            for (int i = StoredRows - 1; i >= 0; i--)
            {
                DateTime at = buffer.StoredAt(now, i);
                if (at < query.From || at > query.To)
                {
                    continue;
                }

                byte[] recordNumber = new byte[sizeof(long)];
                BinaryPrimitives.WriteInt64BigEndian(recordNumber, StoredRows - i);
                byte[] group = buffer.IsEvents ? [] : [StructureTag, (byte)(1 + CountOf(buffer.Values))];
                rows.Add(
                [
                    StructureTag, (byte)(buffer.IsEvents ? 4 : 3), 0x14, .. recordNumber, .. Text(VisibleStringTag, number),
                    .. group, OctetStringTag, DateTimeLength, .. DateTimeBytes(at), .. buffer.Values,
                ]);
            }
        }

        return List(rows);
    }

    private static int CountOf(ReadOnlySpan<byte> values)
    {
        int count = 0;
        for (int at = 0; at < values.Length; at = End(values, at))
        {
            count++;
        }

        return count;
    }

    private static byte[] DateTimeBytes(DateTime at) =>
    [
        (byte)(at.Year >> 8), (byte)at.Year, (byte)at.Month, (byte)at.Day, (byte)(at.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)at.DayOfWeek),
        (byte)at.Hour, (byte)at.Minute, (byte)at.Second, 0xFF, 0x80, 0x00, 0x00,
    ];

    private static byte[] NewRow(string number) =>
        [StructureTag, 5, .. Text(OctetStringTag, number), DoubleLongUnsignedTag, 0, 0, 0, 1, EnumTag, 10, EnumTag, 0, ArrayTag, 0];

    private static byte[] List(List<byte[]> items) => [ArrayTag, .. Length(items.Count), .. items.SelectMany(item => item)];

    private static byte[] Text(byte tag, string text) => [tag, .. Length(text.Length), .. Encoding.ASCII.GetBytes(text)];

    private static byte[] LongUnsigned(ushort value) => [LongUnsignedTag, (byte)(value >> 8), (byte)value];

    private static byte[] Length(int length) => length switch
    {
        < 0x80 => [(byte)length],
        <= byte.MaxValue => [0x81, (byte)length],
        _ => [0x82, (byte)(length >> 8), (byte)length],
    };

    private static string Key(string target, byte index) => target + index.ToString("X2", CultureInfo.InvariantCulture);

    private static string TextOf(byte[] value)
    {
        (int start, int length) = LengthAt(value, 1);
        return Encoding.ASCII.GetString(value, start, length);
    }

    // The parts of an array or a structure that End has checked.
    private static List<byte[]> Items(ReadOnlySpan<byte> value)
    {
        (int at, int count) = LengthAt(value, 1);
        var items = new List<byte[]>();
        for (int i = 0; i < count; i++)
        {
            int end = End(value, at);
            items.Add(value[at..end].ToArray());
            at = end;
        }

        return items;
    }

    // Where the value at this place ends, or -1 when it is cut off or of a type nothing here uses.
    private static int End(ReadOnlySpan<byte> data, int at)
    {
        if (at < 0 || at >= data.Length)
        {
            return -1;
        }

        int end;
        switch (data[at])
        {
            case 0x00:
                end = at + 1;
                break;
            case 0x03 or 0x0F or UnsignedTag or EnumTag:
                end = at + 2;
                break;
            case 0x10 or LongUnsignedTag:
                end = at + 3;
                break;
            case 0x05 or DoubleLongUnsignedTag or 0x17:
                end = at + 5;
                break;
            case 0x14 or 0x15:
                end = at + 9;
                break;
            case OctetStringTag or VisibleStringTag or Utf8StringTag:
                (int start, int length) = LengthAt(data, at + 1);
                end = start < 0 ? -1 : start + length;
                break;
            case ArrayTag or StructureTag:
                (end, int count) = LengthAt(data, at + 1);
                for (int i = 0; i < count && end >= 0; i++)
                {
                    end = End(data, end);
                }

                break;
            default:
                return -1;
        }

        return end <= data.Length ? end : -1;
    }

    // A length and where what it counts starts; (-1, 0) when it is cut off.
    private static (int Start, int Length) LengthAt(ReadOnlySpan<byte> data, int at)
    {
        if (at >= data.Length)
        {
            return (-1, 0);
        }

        if (data[at] < 0x80)
        {
            return (at + 1, data[at]);
        }

        int bytes = data[at] & 0x7F;
        if (bytes is 0 or > 2 || at + bytes >= data.Length)
        {
            return (-1, 0);
        }

        return (at + 1 + bytes, bytes == 1 ? data[at + 1] : BinaryPrimitives.ReadUInt16BigEndian(data[(at + 1)..]));
    }

    /// <summary>Which rows a request for a stored buffer asks for: of the meters from one number to another, between two times of the DCU's clock.</summary>
    private readonly record struct Query(string FirstMeter, DateTime From, string LastMeter, DateTime To)
    {
        public static bool TryRead(ReadOnlySpan<byte> selection, out Query query)
        {
            query = default;
            if (selection.IsEmpty || selection[0] != MeterSelector)
            {
                return false;
            }

            ReadOnlySpan<byte> parameters = selection[1..];
            if (End(parameters, 0) != parameters.Length || parameters[0] != StructureTag
                || Items(parameters) is not [[VisibleStringTag, ..] first, [OctetStringTag, DateTimeLength, ..] from, [VisibleStringTag, ..] last, [OctetStringTag, DateTimeLength, ..] to])
            {
                return false;
            }

            query = new Query(TextOf(first), TimeOf(from), TextOf(last), TimeOf(to));
            return true;
        }

        private static DateTime TimeOf(byte[] value)
            => new(BinaryPrimitives.ReadUInt16BigEndian(value.AsSpan(2)), value[4], value[5], value[7], value[8], value[9], DateTimeKind.Unspecified);
    }
}
