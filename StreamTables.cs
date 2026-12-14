namespace ProjectSchedule.Mpp;

// Shared loading of the "FixedMeta/FixedData + VarMeta/Var2Data" stream pairs.
internal sealed record StreamTables(FixedTable Fixed, Variables Vars)
{
    // Returns null unless all four streams exist; tables are built only after every stream was found.
    internal static StreamTables? TryLoad(Func<string, byte[]?> getStream, string dir, int fixedMetaStride)
    {
        byte[]? meta = getStream(dir + "FixedMeta"), data = getStream(dir + "FixedData");
        byte[]? varMeta = getStream(dir + "VarMeta"), varData = getStream(dir + "Var2Data");
        if (meta == null || data == null || varMeta == null || varData == null) return null;
        return new(new FixedTable(meta, data, fixedMetaStride), new Variables(varMeta, varData));
    }

    // "read" is expected to throw when a stream is missing.
    internal static FixedTable ReadFixed(Func<string, byte[]> read, string dir, string prefix, int stride) =>
        new(read(dir + prefix + "Meta"), read(dir + prefix + "Data"), stride);

    internal static Variables ReadVariables(Func<string, byte[]> read, string dir) =>
        new(read(dir + "VarMeta"), read(dir + "Var2Data"));
}
