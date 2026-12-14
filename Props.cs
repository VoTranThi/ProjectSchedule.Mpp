using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class Props
{
    private readonly Dictionary<int, byte[]> values = [];
    public Props(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return;
        if (bytes.Length < MppTableLayout.PropsHeaderSize) throw new InvalidDataException("Truncated Props header.");
        int count = U16(bytes, 12), pos = MppTableLayout.PropsHeaderSize;
        for (int i = 0; i < count; i++)
        {
            if (pos > bytes.Length - MppTableLayout.PropsEntryStride) throw new InvalidDataException($"Truncated Props: {count} entries declared, {i} present.");
            int size = I32(bytes, pos), key = I32(bytes, pos + 4);
            pos += MppTableLayout.PropsEntryStride;
            if (size > bytes.Length - pos) throw new InvalidDataException($"Props entry {i} size {size} exceeds the table.");
            if (size < 1) break;
            values[key] = bytes.AsSpan(pos, size).ToArray();
            pos = checked(pos + size + (size & 1));
        }
    }
    public byte[]? this[int key] => values.GetValueOrDefault(key);
    public int Number(int key, int fallback) => this[key] switch
    {
        { Length: >= 4 } v => I32(v, 0),
        { Length: >= 2 } v => U16(v, 0),
        _ => fallback
    };
}
