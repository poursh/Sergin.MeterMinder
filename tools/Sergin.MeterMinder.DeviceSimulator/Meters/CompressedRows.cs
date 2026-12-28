using System.Buffers.Binary;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// A profile's answer with null-data in every cell that follows from the row before, as the Blue Book lets a meter send it: a time
/// one capture period later, and any other value that is the same. The first row of an answer is whole.
/// </summary>
internal static class CompressedRows
{
    private const byte Array = 0x01;
    private const byte Structure = 0x02;
    private const byte DoubleLongUnsigned = 0x06;
    private const byte OctetString = 0x09;
    private const byte LongUnsigned = 0x12;
    private const byte NullData = 0x00;
    private const byte DateTimeLength = 12;

    /// <param name="rows">The answer in A-XDR: an array of structures. Its cells may be of the types the simulated profiles hold.</param>
    /// <param name="periodSeconds">The profile's capture period.</param>
    /// <exception cref="InvalidOperationException">A cell is of another type.</exception>
    public static byte[] From(ReadOnlySpan<byte> rows, uint periodSeconds)
    {
        int at = 0;
        Expect(rows, ref at, Array);
        int count = Length(rows, ref at);
        var result = new List<byte>(rows.Length);
        result.AddRange(rows[..at]);
        byte[][] before = [];

        for (int row = 0; row < count; row++)
        {
            int start = at;
            Expect(rows, ref at, Structure);
            byte[][] cells = new byte[Length(rows, ref at)][];
            result.AddRange(rows[start..at]);
            for (int column = 0; column < cells.Length; column++)
            {
                cells[column] = Cell(rows, ref at);
                if (row > 0 && Follows(before[column], cells[column], periodSeconds))
                {
                    result.Add(NullData);
                }
                else
                {
                    result.AddRange(cells[column]);
                }
            }

            before = cells;
        }

        return [.. result];
    }

    // A time that repeats does not follow: the reader would take it for one period later.
    private static bool Follows(byte[] before, byte[] cell, uint periodSeconds)
        => Time(before) is { } earlier && Time(cell) is { } later
            ? later == earlier.AddSeconds(periodSeconds) && before.AsSpan(10).SequenceEqual(cell.AsSpan(10))
            : before.AsSpan().SequenceEqual(cell);

    // The date and time of a COSEM date-time, without its hundredths, deviation and status.
    private static DateTime? Time(byte[] cell)
        => cell is [OctetString, DateTimeLength, ..]
            ? new DateTime(BinaryPrimitives.ReadUInt16BigEndian(cell.AsSpan(2)), cell[4], cell[5], cell[7], cell[8], cell[9], DateTimeKind.Unspecified)
            : null;

    private static byte[] Cell(ReadOnlySpan<byte> data, ref int at)
    {
        int start = at;
        byte type = data[at++];
        int length = type switch
        {
            DoubleLongUnsigned => 4,
            LongUnsigned => 2,
            OctetString => Length(data, ref at),
            _ => throw new InvalidOperationException($"A profile cell of type 0x{type:X2} cannot be compressed."),
        };
        at += length;

        return data[start..at].ToArray();
    }

    // One octet up to 127; above it, 0x80 plus the number of octets that follow.
    private static int Length(ReadOnlySpan<byte> data, ref int at)
    {
        int first = data[at++];
        if (first < 0x80)
        {
            return first;
        }

        int length = 0;
        for (int left = first & 0x7F; left > 0; left--)
        {
            length = (length << 8) | data[at++];
        }

        return length;
    }

    private static void Expect(ReadOnlySpan<byte> data, ref int at, byte type)
    {
        if (data[at++] != type)
        {
            throw new InvalidOperationException("The answer is not an array of structures.");
        }
    }
}
