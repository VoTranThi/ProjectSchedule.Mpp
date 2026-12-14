using static ProjectSchedule.Mpp.Bytes;
namespace ProjectSchedule.Mpp;

internal static class DurationUnits
{
    public const int DefaultMinutesPerDay = 480;
    public const int DefaultMinutesPerWeek = 2400;
    public const int DefaultDaysPerMonth = 20;

    public static double StandardMinutes(int unit, double fallback = 1) =>
        Minutes(unit, DefaultMinutesPerDay, DefaultMinutesPerWeek, DefaultDaysPerMonth, fallback);

    public static double ProjectMinutes(Props props, int unit, double fallback = 1) =>
        ProjectTimeScale.FromProps(props).Minutes(unit, fallback);

    public static double Minutes(int unit, double minutesPerDay, double minutesPerWeek, double daysPerMonth, double fallback = 1) => unit switch
    {
        MppTimeUnit.Minutes or MppTimeUnit.ElapsedMinutes => 1,
        MppTimeUnit.Hours or MppTimeUnit.ElapsedHours => 60,
        MppTimeUnit.Days => minutesPerDay,
        MppTimeUnit.ElapsedDays => 1440,
        MppTimeUnit.Weeks => minutesPerWeek,
        MppTimeUnit.ElapsedWeeks => 10080,
        MppTimeUnit.Months => minutesPerDay * daysPerMonth,
        MppTimeUnit.ElapsedMonths => 43200,
        _ => fallback
    };
}

internal sealed class Values(Props props)
{
    internal static readonly DateTime Epoch = new(1983, 12, 31);
    public ProjectTimeScale TimeScale { get; } = ProjectTimeScale.FromProps(props);

    public static DateTime? Timestamp(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4) return null;
        int days = U16(data, 2), time = U16(data, 0);
        if (days <= 1 || days == MppSignatures.UnsetDateDays) return null;
        var date = Epoch.AddDays(days).AddSeconds(time == MppSignatures.UnsetDateDays ? 0 : time * 6);
        return days < 100 && date.Second != 0 ? null : date;
    }
    public int DefaultUnits { get; } = props.Number(ProjectProp.DefaultUnits, MppTimeUnit.Days);
    public int CriticalSlackLimitDays { get; } = props.Number(ProjectProp.CriticalSlackLimitDays, 0);
    public double ProjectMinutes(int unit, double fallback = 1) => TimeScale.Minutes(unit, fallback);
    public double SlackDays(double value, int unit)
    {
        if (unit == MppTimeUnit.Days || value == 0) return value;
        double minutesPerDay = TimeScale.MinutesPerDay;
        return minutesPerDay == 0 ? 0 : value * ProjectMinutes(unit) / minutesPerDay;
    }
    public double ConvertDuration(double value, int from, int to)
    {
        if (from == to) return value;
        double divisor = ProjectMinutes(to);
        return divisor == 0 ? 0 : value * ProjectMinutes(from) / divisor;
    }
    public int Unit(int raw)
    {
        int unit = raw & MppTimeUnit.UnitMask;
        if (unit == MppTimeUnit.ProjectDefault) unit = DefaultUnits & MppTimeUnit.UnitMask;
        return unit is >= MppTimeUnit.Minutes and <= MppTimeUnit.ElapsedMonths or MppTimeUnit.Percent or MppTimeUnit.ElapsedPercent
            ? unit
            : MppTimeUnit.Days;
    }
    public double? Duration(int? raw, int unit)
    {
        if (raw is null or -1) return null;
        int normalized = Unit(unit);
        double divisor = normalized is MppTimeUnit.Percent or MppTimeUnit.ElapsedPercent ? 1 : ProjectMinutes(normalized) * 10;
        return divisor == 0 ? 0 : raw / divisor;
    }

    public void UpdateTotalSlackAndCritical(MspdiTask detail, int targetUnit)
    {
        var task = detail.Task;
        var schedule = detail.Schedule;
        var flags = detail.Flags;
        if (task.ActualStart != null)
        {
            schedule.TotalSlack = schedule.FinishSlack;
            schedule.TotalSlackUnit = schedule.FinishSlackUnit;
        }
        else if (task.Duration != null && schedule.StartSlack is double startSlack && schedule.FinishSlack is double finishSlack)
        {
            schedule.TotalSlack = Math.Min(
                ConvertDuration(startSlack, schedule.StartSlackUnit, targetUnit),
                ConvertDuration(finishSlack, schedule.FinishSlackUnit, targetUnit));
            schedule.TotalSlackUnit = targetUnit;
        }

        flags.Critical = task.ActualFinish == null &&
            schedule.TotalSlack is double slack &&
            SlackDays(slack, schedule.TotalSlackUnit) <= CriticalSlackLimitDays &&
            task.PercentageComplete.GetValueOrDefault() != 100 &&
            (!flags.Manual || schedule.StartText == null && schedule.FinishText == null && schedule.DurationText == null);
    }

    public static int ResponsibilityKey(Props taskProps)
    {
        var b = taskProps[ProjectProp.TaskFieldAliases];
        if (b == null || b.Length < 12) return -1;
        int end = I32(b, 0), count = I32(b, 8);
        var aliases = new Dictionary<int, string>();
        for (int i = 0, p = 12; i < count && p < end && p <= b.Length - 8; i++, p += 8)
        {
            int id = I32(b, p);
            long name = (long)I32(b, p + 4) + 4;
            if (name >= 0 && name < b.Length && (id & MppSignatures.FieldPrefixMask) == MppSignatures.TaskFieldPrefix)
                aliases[id & MppSignatures.FieldKeyMask] = Unicode(b.AsSpan((int)name));
        }
        foreach (int k in FieldMap.TextKeys)
            if (string.Equals(aliases.GetValueOrDefault(k), "Responsibility", StringComparison.OrdinalIgnoreCase)) return k;
        return -1;
    }
}

internal sealed class Lookup
{
    private readonly Dictionary<int, byte[]> byId = [];
    private readonly Dictionary<Guid, byte[]> byGuid = [];
    public Lookup(Func<string, byte[]?> stream)
    {
        byte[] Read(string path) => stream(path) ?? throw new InvalidDataException("Missing lookup stream: " + path);
        const string dir = MppStreams.OutlineCodeDir;
        if (stream(dir + "FixedMeta") is not { } meta) return;
        var fixed0 = new FixedTable(meta, Read(dir + "FixedData"), MppTableLayout.DefaultFixedMetaStride);
        var fixed1 = StreamTables.ReadFixed(Read, dir, "Fixed2", MppTableLayout.DefaultFixedMetaStride);
        var vars = StreamTables.ReadVariables(Read, dir);
        for (int i = 0; i < fixed0.Count; i++)
        {
            var b = fixed0.Record(i); if (b.Length < 6) continue;
            int uid = U16(b, 4);
            if (!vars.TryGet(uid, MppTableLayout.OutlineCodeValueVarKey, out var valueSpan)) continue;
            byte[] value = valueSpan.ToArray();
            byId[uid] = value;
            var second = fixed1.Record(i);
            if (second.Length >= 16) byGuid[new Guid(second[..16])] = value;
        }
    }
    public static bool Tagged(ReadOnlySpan<byte> b) => b.Length >= 2 && U16(b, 0) is MppSignatures.LookupTextTag or MppSignatures.LookupAltTag;
    public bool TryResolve(ReadOnlySpan<byte> b, out ReadOnlySpan<byte> resolved)
    {
        if (!Tagged(b) || b.Length == 4)
        {
            resolved = b;
            return true;
        }
        if (b.Length < 22)
        {
            resolved = default;
            return false;
        }
        int uid = I32(b, 2);
        byte[]? found = (uid == -1 ? null : byId.GetValueOrDefault(uid)) ?? byGuid.GetValueOrDefault(new Guid(b.Slice(6, 16)));
        if (found == null)
        {
            resolved = default;
            return false;
        }
        resolved = found;
        return true;
    }
}
