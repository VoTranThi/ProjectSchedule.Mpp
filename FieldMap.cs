using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class FieldMap
{
    private readonly Dictionary<int, (int Block, int Offset)> fixedFields = [];
    public int MaxFixed { get; private set; }
    public bool HasVar(int key) => vars.Contains(key);
    private readonly HashSet<int> vars = [];
    public (int Block, int Offset) Fixed(int key) => fixedFields.GetValueOrDefault(key, (-1, -1));
    public static readonly int[] TextKeys = CustomFieldRegistry.TextKeys;
    public static readonly int[] NumberKeys = CustomFieldRegistry.NumberKeys;

    private static readonly (int Key, int Offset)[] DefaultBlock0Fields =
    [
        (86, 0),
        (23, 4),
        (38, 8),
        (39, 12),
        (100, 16),
        (99, 20),
        (21, 24),
        (438, 28),
        (439, 32),
        (160, 36),
        (249, 40),
        (29, 42),
        (181, 46),
        (28, 48),
        (31, 52),
        (17, 56),
        (20, 58),
        (178, 62),
        (35, 64),
        (36, 68),
        (41, 72),
        (42, 76),
        (18, 80),
        (25, 88),
        (32, 90),
        (33, 92),
        (128, 94),
        (200, 96),
        (93, 98),
        (37, 106),
        (40, 110),
        (401, 118)
    ];

    private static readonly (int Key, int Offset)[] DefaultBlock1Fields =
    [
        (1143, 0),
        (1283, 50),
        (1284, 54),
        (1288, 58),
        (1289, 62)
    ];

    private static readonly int[] DefaultVarKeys =
    [
        14, 15, 16, 26, 255, 43, 44, 27, 179,
        1299, 1300, 1301, 1119, 1122, 1285, 1286, 1287,
        .. TextKeys,
        .. NumberKeys,
        .. CustomFieldRegistry.DurationKeys,
        .. CustomFieldRegistry.DurationUnitKeys,
        .. CustomFieldRegistry.AllDateKeys
    ];

    // MPPTaskField.mapMpp14 / FIELD_ARRAY and FieldMap.getFixedDataFieldSize.
    // The last fixed field can be outside the Gantt projection but still sets the record size.
    private static readonly byte[] FixedWidths = BuildFixedWidths();
    private static int FixedWidth(int key) => (uint)key < FixedWidths.Length ? FixedWidths[key] : 0;

    private static byte[] BuildFixedWidths()
    {
        var w = new byte[1414];
        void Keys(byte size, params ReadOnlySpan<int> keys) { foreach (int k in keys) w[k] = size; }
        void Ranges(byte size, params ReadOnlySpan<(int From, int To)> ranges)
        {
            foreach (var (from, to) in ranges) w.AsSpan(from, to - from + 1).Fill(size);
        }

        // Two 5x11 repeating blocks at 482 and 544.
        foreach (int start in (ReadOnlySpan<int>)[482, 544])
            for (int b = start, i = 0; i < 5; i++, b += 11)
            {
                Keys(4, b, b + 1, b + 5);
                Keys(8, b + 2, b + 3, b + 7);
                w[b + 6] = 2;
            }

        // Stride-7 repeating blocks (1173..1247) plus trailing 1250.
        for (int b = 1173; b <= 1243; b += 7)
        {
            w[b] = 2;
            Keys(4, b + 1, b + 2);
            Keys(8, b + 3, b + 4);
        }
        w[1250] = 2;

        // Interleaved 4-byte patterns: 52..65 skipping 54,57,60,63; odd keys in 417..435.
        for (int k = 51; k <= 63; k += 3) Keys(4, k + 1, k + 2);
        for (int k = 417; k <= 435; k += 2) w[k] = 4;

        Ranges(2, (32, 34), (71, 82), (109, 111), (183, 185), (249, 253), (292, 301), (337, 343),
            (403, 413), (649, 678), (839, 848), (969, 988), (1295, 1297), (1381, 1384));
        Keys(2, 17, 19, 24, 25, 85, 92, 98, 128, 129, 132, 152, 178, 179, 181, 200, 202,
            224, 225, 232, 246, 396, 399, 539, 540, 1119, 1122, 1165, 1279, 1281, 1282, 1289, 1332);

        Ranges(4, (20, 23), (27, 31), (35, 46), (99, 101), (103, 105), (265, 291), (437, 439),
            (609, 648), (859, 898), (1299, 1331), (1338, 1340), (1410, 1413));
        Keys(4, 3, 18, 86, 93, 119, 160, 163, 166, 242, 255, 360, 369, 370, 372, 387,
            401, 458, 1152, 1153, 1283, 1284, 1288);

        Ranges(8, (0, 2), (4, 13), (106, 108), (168, 170), (258, 264), (599, 608), (849, 858));
        Keys(8, 83, 120, 164, 165, 441, 480, 541, 1139, 1140, 1171, 1172, 1335);

        Keys(16, 1143, 1144, 1146, 1169);
        return w;
    }

    public FieldMap(Props props)
    {
        var descriptors = props[ProjectProp.TaskDescriptors] ?? props[ProjectProp.TaskDescriptorsAlt];
        if (descriptors == null)
        {
            foreach (var (key, offset) in DefaultBlock0Fields)
                fixedFields[key] = (0, offset);
            foreach (var (key, offset) in DefaultBlock1Fields)
                fixedFields[key] = (1, offset);
            vars.UnionWith(DefaultVarKeys);
            return;
        }
        ParseDescriptors(descriptors, "Truncated task field map.", (id, block, offset) =>
        {
            int key = id & MppSignatures.FieldKeyMask;
            if (offset != MppSignatures.UnsetFieldOffset)
            {
                if ((id & MppSignatures.FieldPrefixMask) == MppSignatures.TaskFieldPrefix)
                    fixedFields[key] = (block, offset);
                if (block == 0) MaxFixed = Math.Max(MaxFixed, offset + FixedWidth(key));
            }
            else if (key != 0) vars.Add(key);
        });
    }

    public static void ParseDescriptors(byte[] descriptors, string truncatedMessage, Action<int, int, int> onEntry)
    {
        if (descriptors.Length % MppTableLayout.FieldDescriptorStride != 0) throw new InvalidDataException(truncatedMessage);
        int last = 0, block = 0;
        for (int p = 0; p < descriptors.Length; p += MppTableLayout.FieldDescriptorStride)
        {
            int offset = U16(descriptors, p + 4), id = I32(descriptors, p + 12), type = U16(descriptors, p + 20);
            if (type is 11 or 100) continue;
            if (offset != MppSignatures.UnsetFieldOffset)
            {
                if (offset < last) block++;
                last = offset;
            }
            onEntry(id, block, offset);
        }
    }
}
