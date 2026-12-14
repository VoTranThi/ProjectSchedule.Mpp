using System.Text;

namespace ProjectSchedule.Mpp;

internal sealed class CompoundFile
{
    internal const int MaxFileSize = 128 * 1024 * 1024;
    internal const int MaxStreamSize = 128 * 1024 * 1024;
    private static ReadOnlySpan<byte> OleSignature => [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1];
    private readonly byte[] file;
    private readonly int sectorSize;
    private readonly int[] fat, miniFat;
    private readonly byte[] miniStream;
    private readonly Dictionary<string, Entry> streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly record struct Entry(string Name, byte Type, int Left, int Right, int Child, int Start, long Size);

    public CompoundFile(string path)
    {
        using var stream = File.OpenRead(path);
        long fileLength = stream.Length;
        if (fileLength < OleFormat.HeaderSize)
            throw new InvalidDataException("Expected a compound document.");
        if (fileLength > MaxFileSize)
            throw new InvalidDataException("Compound document exceeds maximum supported size.");
        file = new byte[checked((int)fileLength)];
        stream.ReadExactly(file);
        var (major, shift, fatCount, difCount) = ParseHeader(file);
        sectorSize = 1 << shift;
        int sectorCount = checked((int)(file.LongLength / sectorSize - 1));
        if (fatCount < 1 || fatCount > sectorCount || difCount < 0 || difCount > sectorCount)
            throw new InvalidDataException("Invalid FAT sizes.");

        fat = BuildFat(sectorCount, fatCount, difCount);
        var entries = ReadDirectoryEntries(major);
        if (entries.Count == 0 || entries[0].Type != OleFormat.DirectoryRootType)
            throw new InvalidDataException("Missing root directory.");

        var root = entries[0];
        miniStream = ReadChain(root.Start, fat, false, root.Size);
        miniFat = ReadMiniFat();
        IndexStreams(entries, root.Child);
    }

    private static (int Major, int Shift, int FatCount, int DifCount) ParseHeader(byte[] bytes)
    {
        if (bytes.Length < OleFormat.HeaderSize || !bytes.AsSpan(0, 8).SequenceEqual(OleSignature))
            throw new InvalidDataException("Expected a compound document.");
        int major = Bytes.U16(bytes, 26), shift = Bytes.U16(bytes, 30);
        if ((major, shift) is not ((3, 9) or (4, 12)) ||
            Bytes.U16(bytes, 28) != OleFormat.ByteOrderLittleEndian ||
            Bytes.U16(bytes, 32) != OleFormat.MiniSectorShift ||
            Bytes.I32(bytes, 56) != OleFormat.MiniStreamCutoff)
            throw new InvalidDataException("Unsupported compound document header.");
        return (major, shift, Bytes.I32(bytes, 44), Bytes.I32(bytes, 72));
    }

    private int[] BuildFat(int sectorCount, int fatCount, int difCount)
    {
        var sectors = ReadFatSectorIds(fatCount, difCount);
        return AssembleFatTable(sectorCount, fatCount, sectors);
    }

    private List<int> ReadFatSectorIds(int fatCount, int difCount)
    {
        var sectors = new List<int>(fatCount);
        var uniqueSectors = new HashSet<int>(fatCount);
        void AddFatIds(ReadOnlySpan<byte> bytes)
        {
            for (int i = 0; i < bytes.Length && sectors.Count < fatCount; i += 4)
            {
                int id = Bytes.I32(bytes, i);
                if (id == OleFormat.FreeSector) continue;
                if (!uniqueSectors.Add(id)) throw new InvalidDataException("Incomplete FAT.");
                sectors.Add(id);
            }
        }

        AddFatIds(file.AsSpan(OleFormat.HeaderDifatOffset, OleFormat.HeaderDifatSize));
        int dif = Bytes.I32(file, 68);
        var visitedDifat = new HashSet<int>();
        for (int i = 0; i < difCount; i++)
        {
            if (!visitedDifat.Add(dif)) throw new InvalidDataException("Cyclic DIFAT.");
            var block = Sector(dif);
            AddFatIds(block[..^4]);
            dif = Bytes.I32(block, sectorSize - 4);
        }
        if (sectors.Count != fatCount) throw new InvalidDataException("Incomplete FAT.");
        return sectors;
    }

    private int[] AssembleFatTable(int sectorCount, int fatCount, List<int> sectors)
    {
        // Some writers append unused sectors after the last sector described by the FAT.
        long maxFatEntries = checked((long)fatCount * (sectorSize / 4));
        var table = new int[checked((int)Math.Min((long)sectorCount, maxFatEntries))];
        int written = 0;
        foreach (int id in sectors)
        {
            var b = Sector(id);
            for (int j = 0; j < sectorSize && written < table.Length; j += 4) table[written++] = Bytes.I32(b, j);
        }
        if (written != table.Length) throw new InvalidDataException("Short FAT.");
        return table;
    }

    private List<Entry> ReadDirectoryEntries(int major)
    {
        var directory = ReadChain(Bytes.I32(file, 48), fat, false, null);
        var entries = new List<Entry>(directory.Length / OleFormat.DirectoryEntrySize);
        for (int pos = 0; pos + OleFormat.DirectoryEntrySize <= directory.Length; pos += OleFormat.DirectoryEntrySize)
        {
            var b = directory.AsSpan(pos, OleFormat.DirectoryEntrySize);
            int nameSize = Bytes.U16(b, 64);
            if (b[66] != 0 && (nameSize is < 2 or > 64 || (nameSize & 1) != 0))
                throw new InvalidDataException("Invalid directory name.");
            entries.Add(new(
                nameSize is >= 2 and <= 64 ? Encoding.Unicode.GetString(b[..(nameSize - 2)]) : "",
                b[66],
                Bytes.I32(b, 68),
                Bytes.I32(b, 72),
                Bytes.I32(b, 76),
                Bytes.I32(b, 116),
                major == 3 ? (uint)Bytes.I32(b, 120) : Bytes.I64(b, 120)));
        }
        return entries;
    }

    private int[] ReadMiniFat()
    {
        int miniFatCount = Bytes.I32(file, 64);
        var mini = ReadChain(Bytes.I32(file, 60), fat, false, checked((long)miniFatCount * sectorSize));
        var table = new int[mini.Length / 4];
        for (int i = 0; i < table.Length; i++) table[i] = Bytes.I32(mini, checked(i * 4));
        return table;
    }

    private void IndexStreams(List<Entry> entries, int rootChild)
    {
        var pending = new Stack<(int Id, string Prefix)>();
        var visited = new HashSet<int>();
        pending.Push((rootChild, ""));
        while (pending.TryPop(out var next))
        {
            if (next.Id == -1) continue;
            if ((uint)next.Id >= entries.Count || !visited.Add(next.Id))
                throw new InvalidDataException("Invalid directory tree.");
            var e = entries[next.Id];
            pending.Push((e.Left, next.Prefix));
            pending.Push((e.Right, next.Prefix));
            string name = next.Prefix + e.Name;
            if (e.Type == OleFormat.DirectoryStorageType) pending.Push((e.Child, name + "/"));
            if (e.Type == OleFormat.DirectoryStreamType && !streams.TryAdd(name, e))
                throw new InvalidDataException("Duplicate directory entry.");
        }
    }

    private ReadOnlySpan<byte> Sector(int id)
    {
        long sectorCount = file.LongLength / sectorSize - 1;
        if (id < 0 || id >= sectorCount) throw new InvalidDataException("Sector outside file.");
        int offset = checked((int)(((long)id + 1) * sectorSize));
        return file.AsSpan(offset, sectorSize);
    }

    private byte[] ReadChain(int start, int[] table, bool small, long? length)
    {
        long maxLength = Math.Min(MaxStreamSize, small ? miniStream.LongLength : file.LongLength);
        if (length is < 0 || length > maxLength) throw new InvalidDataException("Invalid stream size.");
        if (length == 0) return [];
        byte[]? exact = length.HasValue ? new byte[checked((int)length.Value)] : null;
        using var result = exact == null ? new MemoryStream() : null;
        long written = 0;
        var seen = new HashSet<int>();
        for (int id = start; id != OleFormat.EndOfChain; id = table[id])
        {
            if ((uint)id >= table.Length || !seen.Add(id)) throw new InvalidDataException("Invalid sector chain.");
            ReadOnlySpan<byte> block = ReadChainBlock(id, small);
            long remaining = (length ?? maxLength) - written;
            int count = checked((int)Math.Min((long)block.Length, remaining));
            if (count <= 0) throw new InvalidDataException("Overlong sector chain.");
            if (exact != null) block[..count].CopyTo(exact.AsSpan(checked((int)written)));
            else result!.Write(block[..count]);
            written = checked(written + count);
        }
        if (length.HasValue && written != length.Value) throw new InvalidDataException("Short sector chain.");
        return exact ?? result!.ToArray();
    }

    private ReadOnlySpan<byte> ReadChainBlock(int id, bool small)
    {
        if (small)
        {
            long miniSectorCount = miniStream.LongLength / OleFormat.MiniSectorSize;
            if (id >= miniSectorCount) throw new InvalidDataException("Mini-sector outside stream.");
            int miniOffset = checked((int)((long)id * OleFormat.MiniSectorSize));
            return miniStream.AsSpan(miniOffset, OleFormat.MiniSectorSize);
        }
        return Sector(id);
    }

    public byte[]? Optional(string path) => streams.TryGetValue(path, out var e)
        ? ReadChain(e.Start, e.Size < OleFormat.MiniStreamCutoff ? miniFat : fat, e.Size < OleFormat.MiniStreamCutoff, e.Size) : null;
    public byte[] Read(string path) => Optional(path) ?? throw new InvalidDataException("Missing OLE stream: " + path);
}
