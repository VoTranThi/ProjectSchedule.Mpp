using System.Buffers;
using System.Globalization;
using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class TaskDecoder(
    FieldMap map,
    Values values,
    Lookup lookup,
    Variables vars,
    FixedTable first,
    FixedTable second,
    int version,
    int responsibility)
{
    private readonly FieldMap map = map;
    private readonly Values values = values;
    private readonly Lookup lookup = lookup;
    private readonly Variables vars = vars;

    private readonly ref struct FieldSource(
        TaskDecoder owner,
        int uid,
        ReadOnlySpan<byte> firstData,
        ReadOnlySpan<byte> secondData)
    {
        private readonly TaskDecoder owner = owner;
        private readonly int uid = uid;
        private readonly ReadOnlySpan<byte> firstData = firstData;
        private readonly ReadOnlySpan<byte> secondData = secondData;

        public bool TryRaw(int key, int width, out ReadOnlySpan<byte> value)
        {
            var (block, offset) = owner.map.Fixed(key);
            var data = block == 0 ? firstData : secondData;
            if (block is >= 0 and <= 1 && offset >= 0 && offset <= data.Length - width)
            {
                value = data.Slice(offset, width);
                return true;
            }
            if (owner.map.HasVar(key))
                return owner.vars.TryGet(uid, key, out value);
            value = default;
            return false;
        }

        public int? Int(int key) => TryRaw(key, 4, out var v) && v.Length >= 4 ? I32(v, 0) : null;
        public int? Short(int key) => TryRaw(key, 2, out var v) && v.Length >= 2 ? U16(v, 0) : null;

        public DateTime? Date(int key)
        {
            if (!TryRaw(key, 4, out var raw)) return null;
            if (owner.map.HasVar(key))
            {
                if (Lookup.Tagged(raw) && raw.Length == 4)
                    return U16(raw, 2) == MppSignatures.UnsetDateDays ? null : Values.Epoch.AddDays(U16(raw, 2));
                if (!owner.lookup.TryResolve(raw, out raw)) return null;
                if (raw.Length == MppSignatures.CustomTextSentinelLength) return null;
            }
            return Values.Timestamp(raw);
        }

        public string? Text(int key)
        {
            if (!TryRaw(key, 0, out var raw) || !owner.lookup.TryResolve(raw, out var resolved)) return null;
            return Unicode(resolved);
        }

        public int Units(int key, bool variable = false) =>
            Short(key) ?? (owner.map.HasVar(key) ? 0 : variable ? MppTimeUnit.Hours : owner.values.DefaultUnits);

        /// <summary>True when the raw value itself has the custom-text sentinel length.</summary>
        public bool IsRawSentinel(int key, int width) =>
            TryRaw(key, width, out var raw) && raw.Length == MppSignatures.CustomTextSentinelLength;

        /// <summary>True when the value, after lookup resolution, has the custom-text sentinel length.</summary>
        public bool IsResolvedSentinel(int key, int width) =>
            TryRaw(key, width, out var raw) && owner.lookup.TryResolve(raw, out var resolved) &&
            resolved.Length == MppSignatures.CustomTextSentinelLength;

        public DateTime? BaselineDate(int primary, int estimated) =>
            IsResolvedSentinel(primary, 4) ? null : Date(primary) ?? Date(estimated);
    }

    public TaskRow Decode(int uid, int index, bool includeDetails = true)
    {
        var a = first.Record(index, map.MaxFixed);
        var b = second.Record(index);
        var row = includeDetails ? new TaskRow(new MspdiTask()) : new TaskRow();
        row.Task.Id = row.Task.UniqueID = uid;

        if (a.Length == MppSignatures.PlaceholderRecordLength)
        {
            row.IsNull = true;
            if (row.Mspdi != null)
            {
                row.Mspdi.Flags.Active = true;
                row.Mspdi.Metadata.Priority = 500;
            }
            row.Task.SortOrder = I32(a, 4);
            return row;
        }

        if (a.Length < map.MaxFixed)
        {
            DecodePadded(row, uid, a, b, index);
            return row;
        }

        DecodeRecord(row, uid, a, b, index);
        return row;
    }

    private void DecodePadded(TaskRow row, int uid, ReadOnlySpan<byte> shortRecord, ReadOnlySpan<byte> secondData, int index)
    {
        int paddedLength = map.MaxFixed + 8;
        byte[]? rented = paddedLength > 1024 ? ArrayPool<byte>.Shared.Rent(paddedLength) : null;
        try
        {
            Span<byte> padded = rented != null
                ? rented.AsSpan(0, paddedLength)
                : stackalloc byte[paddedLength];
            padded.Clear();
            shortRecord.CopyTo(padded);
            DecodeRecord(row, uid, padded, secondData, index);
        }
        finally
        {
            if (rented != null) ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private void DecodeRecord(TaskRow row, int uid, ReadOnlySpan<byte> firstData, ReadOnlySpan<byte> secondData, int index)
    {
        var source = new FieldSource(this, uid, firstData, secondData);

        DecodeCoreFields(row, source, secondData);
        DecodeNotesAndProgress(row.Task, row.Mspdi, source);

        bool manual = IsManual(index);
        if (row.Mspdi is { } detail)
        {
            DecodeExtendedAttributes(detail, source);
            DecodeFlagsAndClassification(detail, source, firstData, index, manual);
        }

        DecodeScheduleAndSlack(row.Task, row.Mspdi, source, manual);
        DecodeBaseline(row.Task, row.Mspdi, source);
        ApplyNullRowFallback(row, source, firstData);
    }

    private void DecodeCoreFields(TaskRow row, in FieldSource source, ReadOnlySpan<byte> secondData)
    {
        var task = row.Task;
        task.SortOrder = source.Int(TaskField.Id) ?? throw new InvalidDataException("Task ID field missing.");
        row.OutlineLevel = source.Short(TaskField.OutlineLevel) ?? 0;
        if (secondData.Length >= 24) row.Order = I64(secondData, 16);

        var name = source.Text(TaskField.Name);
        row.HasName = name != null;
        task.Name = name ?? "";
        task.WBS = source.Text(TaskField.Wbs);
        task.Responsibility = responsibility < 0 ? "" : source.Text(responsibility) ?? "";
    }

    private void DecodeExtendedAttributes(MspdiTask detail, in FieldSource source)
    {
        DecodeTextAttributes(detail, source);
        DecodeNumberAttributes(detail, source);
        DecodeDurationAttributes(detail, source);
        DecodeDateAttributes(detail, source);
    }

    private static void DecodeTextAttributes(MspdiTask detail, in FieldSource source)
    {
        foreach (int key in FieldMap.TextKeys)
        {
            string? text = source.Text(key);
            if (!string.IsNullOrEmpty(text))
                detail.SetExtendedAttribute(MppSignatures.TaskFieldPrefix | key, new(text, null, null));
        }
    }

    private void DecodeNumberAttributes(MspdiTask detail, in FieldSource source)
    {
        foreach (int key in FieldMap.NumberKeys)
        {
            if (!source.TryRaw(key, 8, out var raw) || !lookup.TryResolve(raw, out var resolved) || resolved.Length < 8) continue;
            double number = BitConverter.Int64BitsToDouble(I64(resolved, 0));
            if (!double.IsFinite(number) || number == 0) continue;
            detail.SetExtendedAttribute(
                MppSignatures.TaskFieldPrefix | key,
                new(Math.Round(number, 2, MidpointRounding.ToEven).ToString("0.##", CultureInfo.InvariantCulture), null, null));
        }
    }

    private void DecodeDurationAttributes(MspdiTask detail, in FieldSource source)
    {
        for (int i = 0; i < CustomFieldRegistry.DurationKeys.Length; i++)
        {
            int key = CustomFieldRegistry.DurationKeys[i];
            if (!source.TryRaw(key, 4, out var raw) || raw.Length < 4) continue;
            if (raw.Length == MppSignatures.CustomTextSentinelLength)
            {
                string text = Unicode(raw);
                if (text.Length != 0)
                    detail.SetExtendedAttribute(MppSignatures.TaskFieldPrefix | key, new(text, null, null));
                continue;
            }
            int unit = values.Unit(source.Units(CustomFieldRegistry.DurationUnitKeys[i], true));
            double? amount = values.Duration(I32(raw, 0), unit);
            if (amount is double nonzero && nonzero != 0)
                detail.SetExtendedAttribute(MppSignatures.TaskFieldPrefix | key, new(null, nonzero, unit));
        }
    }

    private static void DecodeDateAttributes(MspdiTask detail, in FieldSource source)
    {
        foreach (int key in CustomFieldRegistry.AllDateKeys)
        {
            DateTime? date = source.Date(key);
            if (date != null)
                detail.SetExtendedAttribute(
                    MppSignatures.TaskFieldPrefix | key,
                    new(date.Value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture), null, null));
        }
    }

    private static void DecodeNotesAndProgress(GanttTask task, MspdiTask? detail, in FieldSource source)
    {
        task.Notes = source.TryRaw(TaskField.Notes, 0, out var notes) ? NotesReader.Text(notes) : "";
        int? pct = source.Short(TaskField.PercentComplete);
        task.PercentageComplete = pct is >= 0 and <= 100 ? pct : null;
        task.Progress = task.PercentageComplete / 100;

        if (detail != null)
        {
            var percentWork = source.Short(TaskField.PercentWorkComplete);
            detail.Metadata.PercentWorkComplete = percentWork is >= 0 and <= 100 ? percentWork : null;
        }
    }

    private bool IsManual(int index)
    {
        var secondMeta = second.Meta(index);
        return secondMeta.Length >= 12 &&
            (I32(secondMeta, TaskMetaFlags.SecondMetaFlagsOffset) & (version <= 14 ? TaskMetaFlags.V14ManualMask : TaskMetaFlags.V16ManualMask)) != 0;
    }

    private void DecodeFlagsAndClassification(MspdiTask detail, in FieldSource source, ReadOnlySpan<byte> firstData, int index, bool manual)
    {
        DecodeMetaFlags(detail.Flags, source, index, manual);
        DecodeClassification(detail, source, firstData);
    }

    private void DecodeMetaFlags(MspdiTaskFlags flags, in FieldSource source, int index, bool manual)
    {
        var secondMeta = second.Meta(index);
        flags.Manual = manual;
        flags.Active = secondMeta.Length > TaskMetaFlags.SecondMetaFlagsOffset &&
            (secondMeta[TaskMetaFlags.SecondMetaFlagsOffset] & (version <= 14 ? TaskMetaFlags.V14ActiveMask : TaskMetaFlags.V16ActiveMask)) != 0;

        var firstMeta = first.Meta(index);
        flags.Milestone = HasVersionFlag(firstMeta, TaskMetaFlags.Milestone);
        flags.EffortDriven = HasVersionFlag(firstMeta, TaskMetaFlags.EffortDriven);
        flags.LevelAssignments = HasVersionFlag(firstMeta, TaskMetaFlags.LevelAssignments);
        flags.LevelingCanSplit = HasVersionFlag(firstMeta, TaskMetaFlags.LevelingCanSplit);
        flags.IgnoreResourceCalendar = HasVersionFlag(firstMeta, TaskMetaFlags.IgnoreResourceCalendar);
        flags.HideBar = HasVersionFlag(firstMeta, TaskMetaFlags.HideBar);
        flags.Rollup = HasVersionFlag(firstMeta, TaskMetaFlags.Rollup);
        flags.Estimated = (source.Short(TaskField.DurationUnits).GetValueOrDefault() & MppTimeUnit.EstimatedFlag) != 0;
    }

    private static void DecodeClassification(MspdiTask detail, in FieldSource source, ReadOnlySpan<byte> firstData)
    {
        var flags = detail.Flags;
        var metadata = detail.Metadata;

        if (source.TryRaw(TaskField.Guid, 16, out var guidBytes) && guidBytes.Length >= 16)
        {
            var guid = new Guid(guidBytes[..16]);
            if (guid != Guid.Empty) metadata.Guid = guid;
        }

        metadata.SubprojectTaskId = source.Int(TaskField.SubprojectTaskId);
        metadata.SubprojectFile = source.Text(TaskField.SubprojectFile);
        int type = source.Short(TaskField.TaskType) ?? 0;
        metadata.TaskType = type is >= 0 and <= 2 ? type : 2;
        int accrual = source.Short(TaskField.FixedCostAccrual) ?? 3;
        metadata.FixedCostAccrual = accrual is >= 1 and <= 3 ? accrual : 3;
        flags.Recurring = firstData.Length >= TaskMetaFlags.RecurringOffset + 2 && U16(firstData, TaskMetaFlags.RecurringOffset) == TaskMetaFlags.RecurringValue;
        flags.OverAllocated = source.Short(TaskField.OverAllocated).GetValueOrDefault() != 0;
        flags.SubprojectReadOnly = source.Short(TaskField.SubprojectReadOnly).GetValueOrDefault() != 0;
        metadata.PhysicalPercentComplete = source.Short(TaskField.PhysicalPercentComplete).GetValueOrDefault();
        metadata.EarnedValueMethod = source.Short(TaskField.EarnedValueMethod).GetValueOrDefault();
    }

    private void DecodeScheduleAndSlack(GanttTask task, MspdiTask? detail, in FieldSource source, bool manual)
    {
        int? constraintType = source.Short(TaskField.ConstraintType);
        DateTime? lateStart = null, lateFinish = null;
        if (detail != null)
            DecodeScheduleDetails(detail, source, constraintType, out lateStart, out lateFinish);

        DecodeStartFinish(task, source, constraintType, lateStart, lateFinish, manual);

        int rawDurationUnits = source.Units(TaskField.DurationUnits);
        int rawManualDurationUnits = manual ? source.Units(TaskField.ManualDurationUnit) : rawDurationUnits;
        DecodeDurations(task, source, manual, rawDurationUnits, rawManualDurationUnits);

        if (detail != null)
        {
            DecodeDurationUnitsAndRemaining(detail, source, manual, rawDurationUnits, rawManualDurationUnits);
            DecodeSlack(detail, source, rawDurationUnits);
        }
    }

    private void DecodeScheduleDetails(
        MspdiTask detail,
        in FieldSource source,
        int? constraintType,
        out DateTime? lateStart,
        out DateTime? lateFinish)
    {
        var schedule = detail.Schedule;
        var metadata = detail.Metadata;
        schedule.Stop = source.Date(TaskField.Stop);
        schedule.Resume = source.Date(TaskField.Resume);
        metadata.CalendarUniqueId = source.Int(TaskField.CalendarUniqueId);
        int rawLevelingDelayUnit = source.Units(TaskField.LevelingDelayUnit);
        schedule.LevelingDelayUnit = values.Unit(rawLevelingDelayUnit);
        schedule.LevelingDelay = values.Duration(source.Int(TaskField.LevelingDelay), rawLevelingDelayUnit);
        schedule.StartText = source.Text(TaskField.StartText);
        schedule.FinishText = source.Text(TaskField.FinishText);
        schedule.DurationText = source.Text(TaskField.DurationText);
        metadata.Priority = source.Short(TaskField.Priority);
        metadata.ConstraintType = constraintType;
        metadata.ConstraintDate = source.Date(TaskField.ConstraintDate);
        schedule.CreateDate = source.Date(TaskField.CreateDate);
        schedule.EarlyStart = source.Date(TaskField.EarlyStart);
        schedule.EarlyFinish = source.Date(TaskField.EarlyFinish);
        lateStart = schedule.LateStart = source.Date(TaskField.LateStart);
        lateFinish = schedule.LateFinish = source.Date(TaskField.LateFinish);
    }

    private static void DecodeStartFinish(
        GanttTask task,
        in FieldSource source,
        int? constraintType,
        DateTime? lateStart,
        DateTime? lateFinish,
        bool manual)
    {
        task.StartDate = ChooseDate(source.Date(TaskField.ManualStart), source.Date(TaskField.Start), manual);
        task.EndDate = ChooseDate(source.Date(TaskField.ManualFinish), source.Date(TaskField.Finish), manual);
        switch (constraintType)
        {
            case MppConstraint.AsLateAsPossible:
                lateStart ??= source.Date(TaskField.LateStart);
                lateFinish ??= source.Date(TaskField.LateFinish);
                if (Earlier(task.StartDate, lateStart)) task.StartDate = lateStart;
                if (Earlier(task.EndDate, lateFinish)) task.EndDate = lateFinish;
                break;
            case MppConstraint.StartNoLaterThan or MppConstraint.FinishNoLaterThan:
                lateFinish ??= source.Date(TaskField.LateFinish);
                if (Earlier(task.EndDate, task.StartDate)) task.EndDate = lateFinish;
                break;
        }
    }

    private void DecodeDurations(
        GanttTask task,
        in FieldSource source,
        bool manual,
        int rawDurationUnits,
        int rawManualDurationUnits)
    {
        task.Duration = manual
            ? values.Duration(source.Int(TaskField.ManualDuration), rawManualDurationUnits)
            : values.Duration(source.Int(TaskField.Duration), rawDurationUnits);
        task.ActualDuration = values.Duration(source.Int(TaskField.ActualDuration), rawDurationUnits);
        task.ActualStart = source.Date(TaskField.ActualStart);
        task.ActualFinish = source.Date(TaskField.ActualFinish);
    }

    private void DecodeDurationUnitsAndRemaining(
        MspdiTask detail,
        in FieldSource source,
        bool manual,
        int rawDurationUnits,
        int rawManualDurationUnits)
    {
        var schedule = detail.Schedule;
        schedule.ActualDurationUnit = values.Unit(rawDurationUnits);
        schedule.DurationUnit = manual ? values.Unit(rawManualDurationUnits) : schedule.ActualDurationUnit;
        schedule.RemainingDuration = values.Duration(source.Int(TaskField.RemainingDuration), rawDurationUnits);
    }

    private void DecodeSlack(MspdiTask detail, in FieldSource source, int rawDurationUnits)
    {
        var schedule = detail.Schedule;
        schedule.StartSlackUnit = schedule.FinishSlackUnit = schedule.TotalSlackUnit = schedule.FreeSlackUnit = schedule.ActualDurationUnit;
        schedule.StartSlack = values.Duration(source.Int(TaskField.StartSlack), rawDurationUnits);
        schedule.FinishSlack = values.Duration(source.Int(TaskField.FinishSlack), rawDurationUnits);
        schedule.FreeSlack = values.Duration(source.Int(TaskField.FreeSlack), rawDurationUnits);

        values.UpdateTotalSlackAndCritical(detail, schedule.ActualDurationUnit);
    }

    private void DecodeBaseline(GanttTask task, MspdiTask? detail, in FieldSource source)
    {
        task.BaselineStart = source.BaselineDate(TaskField.BaselineStart, TaskField.BaselineEstimatedStart);
        task.BaselineFinish = source.BaselineDate(TaskField.BaselineFinish, TaskField.BaselineEstimatedFinish);
        int rawBaselineDurationUnit = source.Units(TaskField.BaselineDurationUnit, true);
        if (detail != null)
            detail.Schedule.BaselineDurationUnit = values.Unit(rawBaselineDurationUnit);

        if (source.IsRawSentinel(TaskField.BaselineDuration, 4)) return;
        task.BaselineDuration = BaselineDuration(source, TaskField.BaselineDuration, rawBaselineDurationUnit);
        if (task.BaselineDuration == null && !source.IsRawSentinel(TaskField.BaselineEstimatedDuration, 4))
            task.BaselineDuration = BaselineDuration(source, TaskField.BaselineEstimatedDuration, rawBaselineDurationUnit);
    }

    private double? BaselineDuration(in FieldSource source, int key, int rawUnit) =>
        values.Duration(source.Int(key), rawUnit);

    private static void ApplyNullRowFallback(TaskRow row, in FieldSource source, ReadOnlySpan<byte> firstData)
    {
        var task = row.Task;
        if (row.HasName) return;
        if (!MissingDate(task.StartDate) && !MissingDate(task.EndDate))
        {
            DateTime? createDate = row.Mspdi != null ? row.Mspdi.Schedule.CreateDate : source.Date(TaskField.CreateDate);
            if (!MissingDate(createDate)) return;
        }

        row.IsNull = true;
        row.Order = null;
        task.Id = task.UniqueID = I32(firstData, 0);
        task.SortOrder = I32(firstData, 4);
    }

    private bool HasVersionFlag(ReadOnlySpan<byte> data, VersionedFlag flag) =>
        version <= 14 ? HasFlag(data, flag.V14Offset, flag.V14Mask) : HasFlag(data, flag.V16Offset, flag.V16Mask);

    private static bool HasFlag(ReadOnlySpan<byte> data, int offset, int mask) =>
        offset < data.Length && (data[offset] & mask) != 0;

    private static DateTime? ChooseDate(DateTime? primary, DateTime? scheduled, bool manual) =>
        primary == null || !manual && scheduled != null ? scheduled : primary;

    private static bool Earlier(DateTime? x, DateTime? y) =>
        x.HasValue && (!y.HasValue || x.Value < y.Value);

    private static bool MissingDate(DateTime? value) =>
        value == null || value == Values.Epoch;
}
