using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

// Calendar data is read from the source project: the writer creates a new project,
// but the task's calculated variance still uses the original task calendar.
internal sealed class MppCalendars
{
    private enum RecurrenceType
    {
        Single = 1,
        YearlyAbsolute = 2,
        YearlyRelative = 3,
        MonthlyAbsolute = 4,
        MonthlyRelative = 5,
        Weekly = 6,
        Daily = 7
    }

    private readonly Dictionary<int, Calendar> calendars = [];
    private Calendar? defaultCalendar;
    private readonly int defaultUnit;
    private readonly ProjectTimeScale timeScale;

    // Layout of the calendar hours blob (VarKey 8): 7 day blocks, then the exception table, then work weeks.
    private const int DayBlockSize = 60;
    private const int DayTypeOffset = 0;
    private const int DayDefaultType = 1;
    private const int DayRangeCountOffset = 2;
    private const int DayRangeStartOffset = 8;
    private const int DayRangeDurationOffset = 20;
    private const int MaxRangesPerDay = 5;
    private const int SecondsPerDay = 86400;
    private const int ExceptionCountOffset = 420;
    private const int ExceptionTableOffset = 424;
    private const int ExceptionRecordSize = 92;
    private const int ExceptionStartDateOffset = 0;
    private const int ExceptionEndDateOffset = 2;
    private const int ExceptionOccurrencesOffset = 4;
    private const int ExceptionRangeCountOffset = 14;
    private const int ExceptionRangeStartOffset = 20;
    private const int ExceptionRangeDurationOffset = 32;
    private const int ExceptionTypeOffset = 72;
    private const int ExceptionPatternOffset = 76;
    private const int ExceptionNameLengthOffset = 88;
    private const int WorkWeekDaysSize = 420;
    private const int WorkWeekMinSize = 436;
    private const int WorkWeekHeaderSize = 16;
    private const int WorkWeekNameLengthOffset = 12;
    private const int WorkWeeksGapAfterExceptions = 4;
    private const int WeekDayMask = 127;
    private readonly record struct Range(int Start, int End);
    private sealed record ExceptionRange(DateTime Start, DateTime End, Range[] Hours, int Priority = 4);
    private sealed record WorkWeek(DateTime Start, DateTime End, Range[]?[] Days);
    private sealed class Calendar
    {
        internal int Id, ParentId;
        internal string Name = "";
        internal Range[]?[] Days = new Range[7][];
        internal readonly List<ExceptionRange> Exceptions = [];
        internal readonly List<WorkWeek> Weeks = [];
        internal bool UnsupportedRecurring;
        internal DateTime? OpenExceptionStart;
        internal Calendar? Parent;
    }

    internal MppCalendars(Func<string, byte[]?> stream, Props props, int version)
    {
        defaultUnit = props.Number(ProjectProp.DefaultUnits, MppTimeUnit.Days) & MppTimeUnit.UnitMask;
        timeScale = ProjectTimeScale.FromProps(props);
        LoadCalendars(stream, props, version);
    }

    private void LoadCalendars(Func<string, byte[]?> stream, Props props, int version)
    {
        var tables = StreamTables.TryLoad(stream, MppStreams.CalendarDir, MppTableLayout.DefaultFixedMetaStride);
        if (tables == null) return;
        var table = tables.Fixed;
        var variables = tables.Vars;
        byte[]? defaults = props[ProjectProp.DefaultCalendarHours];
        for (int i = 0; i < table.Count; i++)
        {
            var row = table.Record(i);
            for (int p = 0; p + 12 <= row.Length; p += 12)
            {
                if (TryBuildCalendar(row, p, version, variables, defaults, out var cal))
                    calendars.Add(cal.Id, cal);
            }
        }
        LinkAndValidateParents();
        defaultCalendar = ResolveDefaultCalendar(props);
    }

    private bool TryBuildCalendar(ReadOnlySpan<byte> row, int p, int version, Variables variables, byte[]? defaults, out Calendar cal)
    {
        cal = null!;
        int id = I32(row, p + (version > 14 ? 8 : 0));
        int parent = I32(row, p + (version > 14 ? 0 : 4));
        if (id <= 0 || calendars.ContainsKey(id)) return false;
        bool hasRaw = variables.TryGet(id, MppTableLayout.CalendarHoursVarKey, out var raw);
        cal = new Calendar
        {
            Id = id,
            ParentId = parent,
            Name = variables.TryGet(id, MppTableLayout.CalendarNameVarKey, out var nameBytes) ? Unicode(nameBytes) : ""
        };
        bool isBase = parent <= 0 || parent == id;
        bool hasHours = hasRaw || (isBase && defaults != null);
        ReadOnlySpan<byte> hours = hasRaw ? raw : (isBase ? defaults : default);
        for (int day = 0; day < 7; day++)
        {
            var fallback = isBase ? DefaultDay(defaults, day) : null;
            cal.Days[day] = hasHours ? ParseDay(hours, day * DayBlockSize, fallback) : fallback;
        }
        if (hasRaw) ReadExceptions(cal, raw);
        return true;
    }

    private void LinkAndValidateParents()
    {
        foreach (var cal in calendars.Values)
            if (cal.ParentId > 0 && cal.ParentId != cal.Id)
                cal.Parent = calendars.GetValueOrDefault(cal.ParentId);
        foreach (var cal in calendars.Values)
            if (HasInvalidParentChain(cal)) cal.UnsupportedRecurring = true;
    }

    private Calendar ResolveDefaultCalendar(Props props)
    {
        string defaultName = props[ProjectProp.DefaultCalendarName] is byte[] n ? Unicode(n) : "";
        return calendars.Values.FirstOrDefault(c => c.Name == defaultName)
            ?? calendars.Values.FirstOrDefault(c => c.Parent == null && c.Name.Equals("Standard", StringComparison.OrdinalIgnoreCase))
            ?? calendars.Values.FirstOrDefault(c => c.Parent == null)
            ?? new Calendar { Days = Enumerable.Range(0, 7).Select(StandardDay).ToArray() };
    }

    private static Range[] StandardDay(int day) => day is 0 or 6 ? [] : [new(8 * 3600, 12 * 3600), new(13 * 3600, 17 * 3600)];
    private static Range[] DefaultDay(byte[]? defaults, int day) =>
        defaults == null ? StandardDay(day) : ParseDay(defaults, day * DayBlockSize, StandardDay(day)) ?? StandardDay(day);
    private static Range[]? ParseDay(ReadOnlySpan<byte> data, int p, Range[]? fallback)
    {
        if (p < 0 || p + DayBlockSize > data.Length) throw new InvalidDataException("Truncated calendar day.");
        if (U16(data, p + DayTypeOffset) == DayDefaultType) return fallback;
        return ParseTimeRanges(data, p + DayRangeCountOffset, p + DayRangeStartOffset, p + DayRangeDurationOffset, "Invalid calendar time range count.");
    }

    private static Range[] ParseTimeRanges(ReadOnlySpan<byte> data, int countOffset, int startOffset, int durationOffset, string errorMessage)
    {
        int count = U16(data, countOffset);
        if (count > MaxRangesPerDay) throw new InvalidDataException(errorMessage);
        var ranges = new Range[count];
        for (int i = 0; i < count; i++)
        {
            int start = U16(data, startOffset + i * 2) / 10 * 60 % SecondsPerDay;
            int rawEnd = start + U16(data, durationOffset + i * 4) * 6;
            // A range ending exactly at 24:00 keeps end = 86400; wrapping it to 0 would make it empty.
            int end = rawEnd == SecondsPerDay ? SecondsPerDay : rawEnd % SecondsPerDay;
            ranges[i] = new(start, end);
        }
        return ranges;
    }

    private static DateTime Date(ReadOnlySpan<byte> data, int p) => Values.Epoch.AddDays(U16(data, p));
    private static void ReadExceptions(Calendar cal, ReadOnlySpan<byte> raw)
    {
        if (raw.Length <= ExceptionCountOffset) return;
        if (raw.Length < ExceptionTableOffset) throw new InvalidDataException("Truncated calendar exceptions.");
        int count = U16(raw, ExceptionCountOffset), p = ExceptionTableOffset;
        for (int i = 0; i < count; i++)
        {
            if (p + ExceptionRecordSize > raw.Length) throw new InvalidDataException("Truncated calendar exception.");
            var type = (RecurrenceType)U16(raw, p + ExceptionTypeOffset);
            var hours = ParseTimeRanges(raw, p + ExceptionRangeCountOffset, p + ExceptionRangeStartOffset, p + ExceptionRangeDurationOffset, "Invalid calendar exception range count.");
            DateTime startDate = Date(raw, p + ExceptionStartDateOffset), endDate = Date(raw, p + ExceptionEndDateOffset);
            if (type == RecurrenceType.Single || type == RecurrenceType.Daily && U16(raw, p + ExceptionPatternOffset) == 1)
            {
                //  keeps a single ordinary exception with no end date (to == null). Looking up any date on or after
                // its start throws there, so remember only the earliest such start; earlier dates and elapsed units work.
                if (U16(raw, p + ExceptionEndDateOffset) == MppSignatures.UnsetDateDays)
                    cal.OpenExceptionStart = cal.OpenExceptionStart is DateTime open && open <= startDate ? open : startDate;
                else cal.Exceptions.Add(new(startDate, endDate, hours));
            }
            else
            {
                int before = cal.Exceptions.Count;
                if (!ExpandRecurring(cal, raw, p, type, startDate, endDate, hours)) cal.UnsupportedRecurring = true;
                if (cal.Exceptions.Count == before + 1)
                    cal.Exceptions[before] = cal.Exceptions[before] with { Priority = 4 };
            }
            int length = I32(raw, p + ExceptionNameLengthOffset);
            if (length < 0 || length > raw.Length - p - ExceptionRecordSize) throw new InvalidDataException("Invalid calendar exception name.");
            p += ExceptionRecordSize + ((length + 3) & ~3);
        }
        NormalizeExceptions(cal);
        ReadWorkWeeks(cal, raw, p + WorkWeeksGapAfterExceptions);
    }

    private static void NormalizeExceptions(Calendar cal)
    {
        var ordered = cal.Exceptions.Select((item, index) => (item, index))
            .OrderBy(x => x.item.Priority).ThenBy(x => x.index)
            .GroupBy(x => x.item.Start).Select(g => g.Last().item).OrderBy(x => x.Start).ToList();
        cal.Exceptions.Clear();
        cal.Exceptions.AddRange(ordered);
    }

    private static void ReadWorkWeeks(Calendar cal, ReadOnlySpan<byte> raw, int p)
    {
        while (p + WorkWeekMinSize <= raw.Length)
        {
            var days = new Range[]?[7];
            for (int day = 0; day < 7; day++) days[day] = ParseDay(raw, p + day * DayBlockSize, null);
            p += WorkWeekDaysSize;
            DateTime start = Date(raw, p), end = Date(raw, p + 2);
            int length = I32(raw, p + WorkWeekNameLengthOffset);
            if (length < 0 || length > raw.Length - p - WorkWeekHeaderSize) throw new InvalidDataException("Invalid calendar week name.");
            p += WorkWeekHeaderSize + ((length + 3) & ~3);
            cal.Weeks.Add(new(start, end, days));
        }
    }

    // Bytes at p+76..p+78 of an exception record: their meaning depends on the recurrence type.
    private readonly record struct RecurrencePattern(int Byte0, int Byte1, int Byte2, int Word0, int Word2)
    {
        internal static RecurrencePattern Read(ReadOnlySpan<byte> raw, int p)
        {
            int at = p + ExceptionPatternOffset;
            return new(raw[at], raw[at + 1], raw[at + 2], U16(raw, at), U16(raw, at + 2));
        }

        internal int DailyFrequency => Word0;
        internal int WeeklyDayMask => Byte0 & WeekDayMask;
        internal int WeeklyFrequency => Word2;
        internal int MonthlyAbsoluteDay => Byte0;
        internal int MonthlyAbsoluteFrequency => Byte2;
        internal int MonthlyRelativeOrdinal => Byte0;
        internal int MonthlyRelativeDay => Byte1;
        internal int MonthlyRelativeFrequency => Word2;
        internal int YearlyMonth => Byte0;
        internal int YearlyAbsoluteDay => Byte1;
        internal int YearlyRelativeOrdinal => Byte1;
        internal int YearlyRelativeDay => Byte2;

        internal int Frequency(RecurrenceType type) => type switch
        {
            RecurrenceType.Weekly => WeeklyFrequency,
            RecurrenceType.Daily => DailyFrequency,
            RecurrenceType.MonthlyAbsolute => MonthlyAbsoluteFrequency,
            RecurrenceType.MonthlyRelative => MonthlyRelativeFrequency,
            _ => 1
        };
    }

    private static bool ExpandRecurring(Calendar cal, ReadOnlySpan<byte> raw, int p, RecurrenceType type, DateTime start, DateTime end, Range[] hours)
    {
        bool hasEnd = U16(raw, p + ExceptionEndDateOffset) != MppSignatures.UnsetDateDays;
        int occurrences = hasEnd ? int.MaxValue : Math.Max(1, (int)U16(raw, p + ExceptionOccurrencesOffset));
        if (hasEnd && end < start || type is < RecurrenceType.YearlyAbsolute or > RecurrenceType.Daily) return false;
        var pattern = RecurrencePattern.Read(raw, p);
        int frequency = Math.Max(1, pattern.Frequency(type));
        if (type == RecurrenceType.Weekly && pattern.WeeklyDayMask == 0) return true;
        if (type is RecurrenceType.YearlyAbsolute or RecurrenceType.YearlyRelative && pattern.YearlyMonth > 11) return false;
        if (type == RecurrenceType.YearlyAbsolute && pattern.YearlyAbsoluteDay == 0 ||
            type == RecurrenceType.MonthlyAbsolute && pattern.MonthlyAbsoluteDay == 0) return false;
        if (type == RecurrenceType.YearlyRelative && pattern.YearlyRelativeDay is < 3 or > 9 ||
            type == RecurrenceType.MonthlyRelative && pattern.MonthlyRelativeDay is < 3 or > 9) return false;

        //  tests monthly/yearly iteration at the first day of each period,
        // then adds that period's occurrence even when it falls after finishDate.
        DateTime limit = hasEnd
            ? type is RecurrenceType.YearlyAbsolute or RecurrenceType.YearlyRelative or RecurrenceType.MonthlyAbsolute or RecurrenceType.MonthlyRelative
                ? new DateTime(end.Year, end.Month, DateTime.DaysInMonth(end.Year, end.Month))
                : end
            : DateTime.MaxValue.Date;
        int generated = 0;

        bool TryAdd(DateTime date, int priority)
        {
            if (date < start) return true;
            if (date > limit) return false;
            cal.Exceptions.Add(new(date, date, hours, priority));
            return ++generated < occurrences;
        }

        switch (type)
        {
            case RecurrenceType.Daily: ExpandDaily(start, limit, frequency, TryAdd); break;
            case RecurrenceType.Weekly: ExpandWeekly(pattern, start, limit, frequency, TryAdd); break;
            case RecurrenceType.MonthlyAbsolute: ExpandMonthlyAbsolute(pattern, start, limit, frequency, TryAdd); break;
            case RecurrenceType.MonthlyRelative: ExpandMonthlyRelative(pattern, start, limit, frequency, TryAdd); break;
            case RecurrenceType.YearlyAbsolute: ExpandYearlyAbsolute(pattern, start, limit, TryAdd); break;
            case RecurrenceType.YearlyRelative: ExpandYearlyRelative(pattern, start, limit, TryAdd); break;
        }
        return true;
    }

    private static void ExpandDaily(DateTime start, DateTime limit, int frequency, Func<DateTime, int, bool> tryAdd)
    {
        for (DateTime date = start; date <= limit;)
        {
            if (!tryAdd(date, 3) || (DateTime.MaxValue.Date - date).Days < frequency) break;
            date = date.AddDays(frequency);
        }
    }

    private static void ExpandWeekly(RecurrencePattern pattern, DateTime start, DateTime limit, int frequency, Func<DateTime, int, bool> tryAdd)
    {
        int weekMask = pattern.WeeklyDayMask;
        int dayStep = frequency * 7;
        DateTime weekStart = start.AddDays(-(int)start.DayOfWeek);
        while (weekStart <= limit)
        {
            for (int dow = 0; dow < 7; dow++)
            {
                if ((weekMask & (1 << dow)) == 0) continue;
                if ((DateTime.MaxValue.Date - weekStart).Days < dow) return;
                if (!tryAdd(weekStart.AddDays(dow), 0)) return;
            }
            if ((DateTime.MaxValue.Date - weekStart).Days < dayStep) break;
            weekStart = weekStart.AddDays(dayStep);
        }
    }

    private static void ExpandMonthlyAbsolute(RecurrencePattern pattern, DateTime start, DateTime limit, int frequency, Func<DateTime, int, bool> tryAdd)
    {
        int dayNumber = pattern.MonthlyAbsoluteDay;
        int firstMonth = start.Year * 12 + start.Month - 1 + (dayNumber < start.Day ? 1 : 0);
        ExpandMonthly(firstMonth, limit, frequency, (y, m) => new DateTime(y, m, Math.Min(dayNumber, DateTime.DaysInMonth(y, m))), tryAdd);
    }

    private static void ExpandMonthlyRelative(RecurrencePattern pattern, DateTime start, DateTime limit, int frequency, Func<DateTime, int, bool> tryAdd)
    {
        int dayNumber = pattern.MonthlyRelativeOrdinal + 1;
        int relativeDay = pattern.MonthlyRelativeDay - 2;
        int firstMonth = start.Year * 12 + start.Month - 1;
        ExpandMonthly(firstMonth, limit, frequency, (y, m) => ResolveRelativeWeekday(y, m, relativeDay, dayNumber), tryAdd);
    }

    private static void ExpandYearlyAbsolute(RecurrencePattern pattern, DateTime start, DateTime limit, Func<DateTime, int, bool> tryAdd)
    {
        int targetMonth = pattern.YearlyMonth + 1;
        int dayNumber = pattern.YearlyAbsoluteDay;
        ExpandYearly(start.Year, limit.Year, y => new DateTime(y, targetMonth, Math.Min(dayNumber, DateTime.DaysInMonth(y, targetMonth))), tryAdd);
    }

    private static void ExpandYearlyRelative(RecurrencePattern pattern, DateTime start, DateTime limit, Func<DateTime, int, bool> tryAdd)
    {
        int targetMonth = pattern.YearlyMonth + 1;
        int dayNumber = pattern.YearlyRelativeOrdinal + 1;
        int relativeDay = pattern.YearlyRelativeDay - 2;
        ExpandYearly(start.Year, limit.Year, y => ResolveRelativeWeekday(y, targetMonth, relativeDay, dayNumber), tryAdd);
    }

    private static void ExpandMonthly(int firstMonth, DateTime limit, int frequency, Func<int, int, DateTime> resolveDate, Func<DateTime, int, bool> tryAdd)
    {
        int limitMonth = limit.Year * 12 + limit.Month - 1;
        for (int month = firstMonth; month <= limitMonth; month += frequency)
        {
            int year = month / 12, m = month % 12 + 1;
            if (!tryAdd(resolveDate(year, m), 1)) break;
        }
    }

    private static void ExpandYearly(int startYear, int limitYear, Func<int, DateTime> resolveDate, Func<DateTime, int, bool> tryAdd)
    {
        for (int year = startYear; year <= limitYear; year++)
            if (!tryAdd(resolveDate(year), 2)) break;
    }

    private static DateTime ResolveRelativeWeekday(int year, int month, int relativeDay, int dayNumber)
    {
        int targetDow = relativeDay - 1;
        int daysInMonth = DateTime.DaysInMonth(year, month);
        if (dayNumber > 4)
        {
            int lastDow = (int)new DateTime(year, month, daysInMonth).DayOfWeek;
            return new DateTime(year, month, daysInMonth - (lastDow - targetDow + 7) % 7);
        }
        int firstDow = (int)new DateTime(year, month, 1).DayOfWeek;
        return new DateTime(year, month, 1 + (targetDow - firstDow + 7) % 7 + (dayNumber - 1) * 7);
    }

    private const int MaxParentDepth = 32;

    private static bool HasInvalidParentChain(Calendar? cal)
    {
        for (int depth = 0; cal != null; depth++, cal = cal.Parent)
            if (depth > MaxParentDepth) return true;
        return false;
    }

    private static ExceptionRange? FindException(Calendar? cal, DateTime date, int depth = 0)
    {
        if (cal == null || depth > MaxParentDepth) return null;
        if (depth == 0)
            for (var c = cal; c != null; c = c.Parent)
                if (c.OpenExceptionStart is DateTime open && date >= open)
                    throw new NotSupportedException("Calendar recurrence cannot be evaluated for variance.");
        int low = 0, high = cal.Exceptions.Count - 1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            var item = cal.Exceptions[mid];
            if (date < item.Start) high = mid - 1;
            else if (date > item.End) low = mid + 1;
            else return item;
        }
        return FindException(cal.Parent, date, depth + 1);
    }
    private static WorkWeek? FindWeek(Calendar? cal, DateTime date, int depth = 0)
    {
        if (cal == null || depth > MaxParentDepth) return null;
        return cal.Weeks.FirstOrDefault(w => w.Start <= date && date <= w.End)
            ?? FindWeek(cal.Parent, date, depth + 1);
    }
    private static Range[] Hours(Calendar? cal, int day, int depth = 0) =>
        cal == null || depth > MaxParentDepth ? [] : cal.Days[day] ?? Hours(cal.Parent, day, depth + 1);
    private static bool Supported(Calendar? cal, int depth = 0) =>
        cal == null || depth > MaxParentDepth ? depth <= MaxParentDepth : !cal.UnsupportedRecurring && Supported(cal.Parent, depth + 1);

    internal bool HasCalendar(int? id) => id is int value && calendars.ContainsKey(value);

    internal long? Variance(int? calendarId, DateTime? baseline, DateTime? current)
    {
        double? duration = WorkDuration(calendarId, baseline, current, defaultUnit);
        if (duration is null or 0) return null;
        double targetUnitMinutes = DurationUnits.StandardMinutes(defaultUnit);
        long value = (long)((duration.Value * targetUnitMinutes) * 10);
        return value == 0 ? null : value;
    }

    internal double? WorkDuration(int? calendarId, DateTime? baseline, DateTime? current, int unit)
    {
        if (baseline == null || current == null) return null;
        if (baseline == current) return 0;
        Calendar? cal = calendarId is int id ? calendars.GetValueOrDefault(id) : null;
        cal ??= defaultCalendar;
        if (!Supported(cal)) throw new NotSupportedException("Calendar recurrence cannot be evaluated for variance.");
        bool negative = baseline > current;
        DateTime start = negative ? current.Value : baseline.Value;
        DateTime end = negative ? baseline.Value : current.Value;
        double milliseconds;
        if (unit is MppTimeUnit.ElapsedMinutes or MppTimeUnit.ElapsedHours or MppTimeUnit.ElapsedDays or MppTimeUnit.ElapsedWeeks or MppTimeUnit.ElapsedMonths)
            milliseconds = Math.Truncate((end - start).TotalMinutes) * 60000;
        else
        {
            long seconds = 0;
            for (DateTime day = start.Date; day <= end.Date; day = day.AddDays(1))
            {
                var exception = FindException(cal, day);
                var week = exception == null ? FindWeek(cal, day) : null;
                int weekday = (int)day.DayOfWeek;
                var hours = exception?.Hours ?? (week == null ? Hours(cal, weekday) : week.Days[weekday] ?? Hours(cal?.Parent, weekday));
                int from = day == start.Date ? (int)start.TimeOfDay.TotalSeconds : 0;
                int to = day == end.Date ? (int)end.TimeOfDay.TotalSeconds : 86400;
                foreach (var range in hours) seconds += Math.Max(0, Math.Min(to, range.End) - Math.Max(from, range.Start));
            }
            milliseconds = seconds * 1000.0;
        }
        double sourceUnitMinutes = timeScale.Minutes(unit);
        double duration = sourceUnitMinutes == 0 ? 0 : milliseconds / (sourceUnitMinutes * 60 * 1000);
        return negative ? -duration : duration;
    }
}