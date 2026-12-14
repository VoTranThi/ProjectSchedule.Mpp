using System.Collections.Frozen;

namespace ProjectSchedule.Mpp;

internal static class CustomFieldRegistry
{
    public static readonly int[] TextKeys = [51, 54, 57, 60, 63, 66, 67, 68, 69, 70, .. Enumerable.Range(317, 20)];
    public static readonly int[] NumberKeys = [.. Enumerable.Range(87, 5), .. Enumerable.Range(302, 15)];
    public static readonly int[] DurationKeys = [103, 104, 105, .. Enumerable.Range(275, 7)];
    public static readonly int[] DurationUnitKeys = [183, 184, 185, .. Enumerable.Range(337, 7)];
    public static readonly int[] DateKeys = [.. Enumerable.Range(265, 10)];
    public static readonly int[] StartKeys = [52, 55, 58, 61, 64, 282, 284, 286, 288, 290];
    public static readonly int[] FinishKeys = [53, 56, 59, 62, 65, 283, 285, 287, 289, 291];
    public static readonly int[] AllDateKeys = [.. DateKeys, .. StartKeys, .. FinishKeys];

    private static readonly FrozenDictionary<int, string> Names = BuildNames();

    public static string? GetName(int key) => Names.GetValueOrDefault(key);

    private static FrozenDictionary<int, string> BuildNames()
    {
        var map = new Dictionary<int, string>();
        AddSeries(map, "Text", TextKeys);
        AddSeries(map, "Number", NumberKeys);
        AddSeries(map, "Duration", DurationKeys);
        AddSeries(map, "Date", DateKeys);
        AddSeries(map, "Start", StartKeys);
        AddSeries(map, "Finish", FinishKeys);
        return map.ToFrozenDictionary();
    }

    private static void AddSeries(Dictionary<int, string> map, string prefix, int[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
            map[keys[i]] = prefix + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
