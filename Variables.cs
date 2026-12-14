using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class Variables
{
    private readonly Dictionary<(int, int), int> offsets = [];
    private readonly HashSet<int> ids = [];
    private readonly byte[] data;
    public Variables(byte[] meta, byte[] data)
    {
        this.data = data;
        if (meta.Length < MppTableLayout.VarMetaHeaderSize || (uint)I32(meta, 0) is not (0 or MppSignatures.FixedMetaMagic)) throw new InvalidDataException("Invalid VarMeta.");
        int count = I32(meta, 8), physical = (meta.Length - MppTableLayout.VarMetaHeaderSize) / MppTableLayout.VarMetaEntryStride;
        // Entries beyond the declared count are tolerated (seen in real files); a count that exceeds the entries present is damage.
        if (count < 0 || count > physical) throw new InvalidDataException($"VarMeta declares {count} entries but holds {physical}.");
        for (int i = 0; i < count; i++)
        {
            int p = MppTableLayout.VarMetaHeaderSize + i * MppTableLayout.VarMetaEntryStride, id = I32(meta, p);
            offsets[(id, U16(meta, p + 8))] = I32(meta, p + 4);
            ids.Add(id);
        }
    }
    public bool Has(int uid) => ids.Contains(uid);
    public byte[]? Get(int uid, int key) => TryGet(uid, key, out var value) ? value.ToArray() : null;
    public bool TryGet(int uid, int key, out ReadOnlySpan<byte> value)
    {
        if (!offsets.TryGetValue((uid, key), out int p) || p < 0 || p > data.Length - 4)
        {
            value = default;
            return false;
        }
        int n = I32(data, p);
        if (n < 0 || n > data.Length - p - 4)
        {
            value = default;
            return false;
        }
        value = data.AsSpan(p + 4, n);
        return true;
    }
}
