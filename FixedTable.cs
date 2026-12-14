using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class FixedTable
{
    private const int MinSecondStride = 92;
    private const int MaxSecondStride = 96;

    private readonly byte[] meta, data;
    private readonly int stride;
    public int Count => (meta.Length - MppTableLayout.FixedMetaHeaderSize) / stride;
    public int Declared => I32(meta, 8);
    public FixedTable(byte[] meta, byte[] data, int stride)
    {
        if (meta.Length < MppTableLayout.FixedMetaHeaderSize || (uint)I32(meta, 0) != MppSignatures.FixedMetaMagic) throw new InvalidDataException("Invalid FixedMeta header.");
        this.meta = meta; this.data = data; this.stride = stride;
    }
    public static int SecondStride(byte[] meta, int otherCount)
    {
        int length = meta.Length - MppTableLayout.FixedMetaHeaderSize, declared = I32(meta, 8), best = MinSecondStride;
        long bestDelta = long.MinValue;
        for (int size = MinSecondStride; size <= MaxSecondStride; size++)
        {
            if (length % size != 0) continue;
            if (length / size == otherCount) return size;
            long delta = (long)declared * size - length;
            if (delta <= 0 && delta > bestDelta) { best = size; bestDelta = delta; }
        }
        return best;
    }
    public ReadOnlySpan<byte> Meta(int i) => (uint)i < Count ? meta.AsSpan(MppTableLayout.FixedMetaHeaderSize + i * stride, stride) : default;
    public ReadOnlySpan<byte> Record(int i, int max = 0, int exact = 0)
    {
        if ((uint)i >= Count) return [];
        int offset = I32(Meta(i), 4);
        if ((uint)offset > data.Length) return [];
        int available = data.Length - offset;
        long size = exact > 0 ? exact : i + 1 < Count ? (long)I32(Meta(i + 1), 4) - offset : available;
        if (size < 0 || size > available) size = available;
        if (max > 0) size = Math.Min(size, max);
        return data.AsSpan(offset, (int)size);
    }
}
