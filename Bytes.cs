using System.Buffers.Binary;
using System.Text;

namespace ProjectSchedule.Mpp;

internal static class Bytes
{
    public static ushort U16(ReadOnlySpan<byte> b, int offset)
    {
        if ((uint)offset > (uint)b.Length || b.Length - offset < sizeof(ushort)) ThrowOutOfRange(offset, sizeof(ushort), b.Length);
        return BinaryPrimitives.ReadUInt16LittleEndian(b[offset..]);
    }

    public static int I32(ReadOnlySpan<byte> b, int offset)
    {
        if ((uint)offset > (uint)b.Length || b.Length - offset < sizeof(int)) ThrowOutOfRange(offset, sizeof(int), b.Length);
        return BinaryPrimitives.ReadInt32LittleEndian(b[offset..]);
    }

    public static long I64(ReadOnlySpan<byte> b, int offset)
    {
        if ((uint)offset > (uint)b.Length || b.Length - offset < sizeof(long)) ThrowOutOfRange(offset, sizeof(long), b.Length);
        return BinaryPrimitives.ReadInt64LittleEndian(b[offset..]);
    }

    public static string Unicode(ReadOnlySpan<byte> b)
    {
        int n = 0;
        while (n + 1 < b.Length && U16(b, n) != 0) n += 2;
        return Encoding.Unicode.GetString(b[..n]);
    }

    private static void ThrowOutOfRange(int offset, int size, int length) =>
        throw new InvalidDataException($"Read of {size} bytes at offset {offset} exceeds buffer length {length}.");
}
