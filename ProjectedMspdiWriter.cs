using System.Globalization;
using System.Text;
using System.Xml;

namespace ProjectSchedule.Mpp;

/// <summary>Writes the fields available from the current GetTasks projection.</summary>
public static class ProjectedMspdiWriter
{
    private const string XmlNamespace = "http://schemas.microsoft.com/project";
    private static readonly XmlWriterSettings WriterSettings = new()
    {
        Encoding = new UTF8Encoding(false),
        Indent = true,
        CloseOutput = false
    };

    private readonly record struct ProjectedAssignment(
        int UniqueId,
        int TaskUniqueId,
        double PercentWorkComplete,
        DateTime? Start,
        DateTime? Finish,
        DateTime? ActualFinish,
        double Work,
        double ActualWork,
        double RemainingWork,
        int DurationUnit);

    public static void Write(Stream output, IReadOnlyList<MspdiTask> tasks, DateTime? currentDate = null) =>
        Write(output, tasks, MspdiProjectOptions.Default, currentDate);

    public static void Write(Stream output, IReadOnlyList<MspdiTask> tasks, MspdiProjectOptions options, DateTime? currentDate = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(options);

        using var writer = XmlWriter.Create(output, WriterSettings);

        writer.WriteStartDocument();
        writer.WriteStartElement("Project", XmlNamespace);

        WriteProjectHeader(writer, tasks, options, currentDate ?? DateTime.Now);
        WriteExtendedAttributeDefinitions(writer, tasks);
        writer.WriteElementString("Calendars", XmlNamespace, "");
        WriteTasks(writer, tasks, options);
        writer.WriteElementString("Resources", XmlNamespace, "");
        WriteAssignments(writer, tasks, options);

        writer.WriteEndElement();
        writer.WriteEndDocument();
    }

    private static void WriteProjectHeader(XmlWriter writer, IReadOnlyList<MspdiTask> tasks, MspdiProjectOptions options, DateTime currentDate)
    {
        var (startDate, finishDate) = ComputeProjectDateBounds(tasks);

        WriteHeaderIdentity(writer, options, startDate, finishDate);
        WriteHeaderCalendarDefaults(writer, options);
        WriteHeaderBehavior(writer, options);
        WriteHeaderTail(writer, options, currentDate);
    }

    private static void WriteHeaderIdentity(XmlWriter writer, MspdiProjectOptions options, DateTime? startDate, DateTime? finishDate)
    {
        FieldInt(writer, "SaveVersion", options.SaveVersion);
        Field(writer, "Name", options.Name);
        Field(writer, "Title", options.Title);
        FieldBool(writer, "ScheduleFromStart", options.ScheduleFromStart);
        FieldDate(writer, "StartDate", startDate);
        FieldDate(writer, "FinishDate", finishDate);
        FieldInt(writer, "FYStartDate", options.FYStartDate);
        FieldInt(writer, "CriticalSlackLimit", options.CriticalSlackLimit);
        FieldInt(writer, "CurrencyDigits", options.CurrencyDigits);
        Field(writer, "CurrencySymbol", options.CurrencySymbol);
        FieldInt(writer, "CurrencySymbolPosition", options.CurrencySymbolPosition);
    }

    private static void WriteHeaderCalendarDefaults(XmlWriter writer, MspdiProjectOptions options)
    {
        FieldInt(writer, "CalendarUID", options.CalendarUid);
        Field(writer, "DefaultStartTime", options.DefaultStartTime);
        FieldInt(writer, "MinutesPerDay", options.MinutesPerDay);
        FieldInt(writer, "MinutesPerWeek", options.MinutesPerWeek);
        FieldInt(writer, "DaysPerMonth", options.DaysPerMonth);
        FieldInt(writer, "DefaultTaskType", options.DefaultTaskType);
        FieldInt(writer, "DefaultFixedCostAccrual", options.DefaultFixedCostAccrual);
        FieldInt(writer, "DurationFormat", options.DurationFormat);
        FieldInt(writer, "WorkFormat", options.WorkFormat);
    }

    private static void WriteHeaderBehavior(XmlWriter writer, MspdiProjectOptions options)
    {
        FieldBool(writer, "EditableActualCosts", options.EditableActualCosts);
        FieldBool(writer, "HonorConstraints", options.HonorConstraints);
        FieldInt(writer, "EarnedValueMethod", options.EarnedValueMethod);
        FieldBool(writer, "InsertedProjectsLikeSummary", options.InsertedProjectsLikeSummary);
        FieldBool(writer, "MultipleCriticalPaths", options.MultipleCriticalPaths);
        FieldBool(writer, "NewTasksEffortDriven", options.NewTasksEffortDriven);
        FieldBool(writer, "NewTasksEstimated", options.NewTasksEstimated);
        FieldBool(writer, "SplitsInProgressTasks", options.SplitsInProgressTasks);
        FieldBool(writer, "SpreadActualCost", options.SpreadActualCost);
        FieldBool(writer, "SpreadPercentComplete", options.SpreadPercentComplete);
        FieldBool(writer, "TaskUpdatesResource", options.TaskUpdatesResource);
        FieldInt(writer, "FiscalYearStart", options.FiscalYearStart);
        FieldInt(writer, "WeekStartDay", options.WeekStartDay);
        FieldBool(writer, "MoveCompletedEndsBack", options.MoveCompletedEndsBack);
        FieldBool(writer, "MoveRemainingStartsBack", options.MoveRemainingStartsBack);
        FieldBool(writer, "MoveRemainingStartsForward", options.MoveRemainingStartsForward);
        FieldBool(writer, "MoveCompletedEndsForward", options.MoveCompletedEndsForward);
        FieldInt(writer, "BaselineForEarnedValue", options.BaselineForEarnedValue);
        FieldBool(writer, "AutoAddNewResourcesAndTasks", options.AutoAddNewResourcesAndTasks);
    }

    private static void WriteHeaderTail(XmlWriter writer, MspdiProjectOptions options, DateTime currentDate)
    {
        FieldDate(writer, "CurrentDate", currentDate);
        FieldInt(writer, "MicrosoftProjectServerURL", options.MicrosoftProjectServerUrl);
        FieldBool(writer, "Autolink", options.Autolink);
        FieldInt(writer, "NewTaskStartDate", options.NewTaskStartDate);
        FieldBool(writer, "NewTasksAreManual", options.NewTasksAreManual);
        FieldInt(writer, "DefaultTaskEVMethod", options.DefaultTaskEVMethod);
        FieldBool(writer, "ProjectExternallyEdited", options.ProjectExternallyEdited);
        FieldBool(writer, "ActualsInSync", options.ActualsInSync);
        FieldBool(writer, "RemoveFileProperties", options.RemoveFileProperties);
        FieldBool(writer, "AdminProject", options.AdminProject);
    }

    private static (DateTime? Start, DateTime? Finish) ComputeProjectDateBounds(IReadOnlyList<MspdiTask> tasks)
    {
        DateTime? minStart = null;
        DateTime? maxFinish = null;
        foreach (var item in tasks)
        {
            if (item.Task.UniqueID == 0) continue;
            DateTime? start = item.Flags.Milestone
                ? item.Task.ActualFinish ?? item.Task.EndDate
                : item.Task.ActualStart ?? item.Task.StartDate;
            if (start.HasValue && (!minStart.HasValue || start.Value < minStart.Value))
                minStart = start;

            DateTime? finish = item.Task.ActualFinish ?? item.Task.EndDate;
            if (finish.HasValue && (!maxFinish.HasValue || finish.Value > maxFinish.Value))
                maxFinish = finish;
        }
        return (minStart, maxFinish);
    }

    private static void WriteExtendedAttributeDefinitions(XmlWriter writer, IReadOnlyList<MspdiTask> tasks)
    {
        writer.WriteStartElement("ExtendedAttributes", XmlNamespace);
        foreach (int id in tasks.SelectMany(item => item.ExtendedAttributes.Keys).Distinct().Order())
        {
            string? name = CustomFieldRegistry.GetName(id & MppSignatures.FieldKeyMask);
            if (name == null) continue;
            writer.WriteStartElement("ExtendedAttribute", XmlNamespace);
            FieldInt(writer, "FieldID", id);
            Field(writer, "FieldName", name);
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }

    private static void WriteTasks(XmlWriter writer, IReadOnlyList<MspdiTask> tasks, MspdiProjectOptions options)
    {
        writer.WriteStartElement("Tasks", XmlNamespace);
        foreach (var detailed in tasks)
            WriteTask(writer, detailed, options);
        writer.WriteEndElement();
    }

    private static void WriteTask(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        writer.WriteStartElement("Task", XmlNamespace);
        WriteTaskIdentity(writer, detailed);
        WriteTaskDates(writer, detailed, options);
        WriteTaskFlags(writer, detailed);
        WriteTaskSlack(writer, detailed, options);
        WriteTaskProgress(writer, detailed, options);
        WriteTaskConstraints(writer, detailed);
        WriteTaskLeveling(writer, detailed, options);

        WritePredecessorLinks(writer, detailed.Predecessors, options);
        WriteTaskExtendedAttributes(writer, detailed.ExtendedAttributes, options);
        WriteBaseline(writer, detailed, options);

        WriteTaskTextAndManual(writer, detailed, options);
        writer.WriteEndElement();
    }

    private static void WriteTaskIdentity(XmlWriter writer, MspdiTask detailed)
    {
        var task = detailed.Task;
        var flags = detailed.Flags;
        var metadata = detailed.Metadata;
        FieldInt(writer, "UID", task.UniqueID);
        Field(writer, "GUID", metadata.Guid?.ToString("D").ToUpperInvariant());
        FieldInt(writer, "ID", task.SortOrder);
        Field(writer, "Name", flags.HasName ? task.Name : null);
        FieldBool(writer, "Active", flags.Active);
        FieldBool(writer, "Manual", flags.Manual);
        FieldInt(writer, "Type", metadata.TaskType);
        FieldBool(writer, "IsNull", flags.IsNull);
    }

    private static void WriteTaskDates(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var task = detailed.Task;
        var flags = detailed.Flags;
        var schedule = detailed.Schedule;
        var metadata = detailed.Metadata;
        FieldDate(writer, "CreateDate", schedule.CreateDate);
        Field(writer, "WBS", task.WBS);
        Field(writer, "OutlineNumber", metadata.OutlineNumber);
        FieldInt(writer, "OutlineLevel", flags.IsNull ? null : metadata.OutlineLevel);
        FieldInt(writer, "Priority", metadata.Priority);
        FieldDate(writer, "Start", task.StartDate);
        FieldDate(writer, "Finish", task.EndDate);
        FieldDuration(writer, "Duration", task.Duration ?? 0, schedule.DurationUnit, options);
        FieldInt(writer, "DurationFormat", schedule.DurationUnit + (flags.Estimated ? MppTimeUnit.EstimatedFlag : 0));
        FieldDate(writer, "Stop", schedule.Stop);
        FieldDate(writer, "Resume", schedule.Resume);
        Field(writer, "ResumeValid", "0");
    }

    private static void WriteTaskFlags(XmlWriter writer, MspdiTask detailed)
    {
        var flags = detailed.Flags;
        var metadata = detailed.Metadata;
        FieldBool(writer, "EffortDriven", flags.EffortDriven);
        FieldBool(writer, "Recurring", flags.Recurring);
        FieldBool(writer, "OverAllocated", flags.OverAllocated);
        FieldBool(writer, "Estimated", flags.Estimated);
        FieldBool(writer, "Milestone", flags.Milestone);
        FieldBool(writer, "Summary", flags.Summary);
        FieldBool(writer, "Critical", flags.Critical);
        FieldBool(writer, "IsSubproject", !string.IsNullOrEmpty(metadata.SubprojectFile));
        FieldBool(writer, "IsSubprojectReadOnly", flags.SubprojectReadOnly);
        FieldBool(writer, "ExternalTask", metadata.SubprojectTaskId.GetValueOrDefault() != 0);
    }

    private static void WriteTaskSlack(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var schedule = detailed.Schedule;
        FieldDate(writer, "EarlyStart", schedule.EarlyStart);
        FieldDate(writer, "EarlyFinish", schedule.EarlyFinish);
        FieldDate(writer, "LateStart", schedule.LateStart);
        FieldDate(writer, "LateFinish", schedule.LateFinish);
        Field(writer, "StartVariance", schedule.StartVariance?.ToString(CultureInfo.InvariantCulture));
        Field(writer, "FinishVariance", schedule.FinishVariance?.ToString(CultureInfo.InvariantCulture));
        Field(writer, "FreeSlack", FormatSlack(schedule.FreeSlack, schedule.FreeSlackUnit, options));
        Field(writer, "TotalSlack", FormatSlack(schedule.TotalSlack, schedule.TotalSlackUnit, options));
        Field(writer, "StartSlack", FormatSlack(schedule.StartSlack, schedule.StartSlackUnit, options));
        Field(writer, "FinishSlack", FormatSlack(schedule.FinishSlack, schedule.FinishSlackUnit, options));
    }

    private static void WriteTaskProgress(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var task = detailed.Task;
        var schedule = detailed.Schedule;
        var metadata = detailed.Metadata;
        FieldInt(writer, "FixedCostAccrual", metadata.FixedCostAccrual);
        FieldDouble(writer, "PercentComplete", task.PercentageComplete);
        FieldInt(writer, "PercentWorkComplete", metadata.PercentWorkComplete);
        FieldDate(writer, "ActualStart", task.ActualStart);
        FieldDate(writer, "ActualFinish", task.ActualFinish);
        if (task.ActualDuration is double actual && actual != 0)
            FieldDuration(writer, "ActualDuration", actual, schedule.ActualDurationUnit, options);
        var (remaining, remainingUnit) = ResolveRemainingDuration(detailed);
        if (remaining is double remainingValue && remainingValue != 0)
            FieldDuration(writer, "RemainingDuration", remainingValue, remainingUnit, options);
    }

    private static void WriteTaskConstraints(XmlWriter writer, MspdiTask detailed)
    {
        var task = detailed.Task;
        var metadata = detailed.Metadata;
        FieldInt(writer, "ConstraintType", metadata.ConstraintType);
        // Projected XML leaves <Calendars> empty, so non-default task calendars are omitted rather than dangling.
        Field(writer, "CalendarUID", metadata.CalendarUniqueId is null or -1 ? "-1" : null);
        FieldDate(writer, "ConstraintDate", metadata.ConstraintDate);
    }

    private static void WriteTaskLeveling(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var task = detailed.Task;
        var flags = detailed.Flags;
        var schedule = detailed.Schedule;
        var metadata = detailed.Metadata;
        FieldBool(writer, "LevelAssignments", flags.LevelAssignments);
        FieldBool(writer, "LevelingCanSplit", flags.LevelingCanSplit);
        if (schedule.LevelingDelay is double delay)
        {
            Field(writer, "LevelingDelay", FormatTenthsOfMinutes(delay, schedule.LevelingDelayUnit, options));
            FieldInt(writer, "LevelingDelayFormat", schedule.LevelingDelayUnit);
        }
        FieldBool(writer, "IgnoreResourceCalendar", flags.IgnoreResourceCalendar);
        Field(writer, "Notes", string.IsNullOrEmpty(task.Notes) ? null : task.Notes);
        FieldBool(writer, "HideBar", flags.HideBar);
        FieldBool(writer, "Rollup", flags.Rollup);
        FieldInt(writer, "PhysicalPercentComplete", flags.IsNull ? null : metadata.PhysicalPercentComplete);
        FieldInt(writer, "EarnedValueMethod", metadata.EarnedValueMethod);
    }

    private static void WriteTaskTextAndManual(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var task = detailed.Task;
        var flags = detailed.Flags;
        var schedule = detailed.Schedule;
        Field(writer, "StartText", schedule.StartText);
        Field(writer, "FinishText", schedule.FinishText);
        Field(writer, "DurationText", schedule.DurationText);
        if (flags.Manual)
        {
            FieldDate(writer, "ManualStart", task.StartDate);
            FieldDate(writer, "ManualFinish", task.EndDate);
            if (task.Duration is double manualDuration && manualDuration != 0)
                FieldDuration(writer, "ManualDuration", manualDuration, schedule.DurationUnit, options);
        }
    }

    // A stored value is in the actual-duration unit; the fallback derives from Task.Duration, which is in DurationUnit (manual unit for manual tasks).
    private static (double? Value, int Unit) ResolveRemainingDuration(MspdiTask detailed)
    {
        var schedule = detailed.Schedule;
        if (schedule.RemainingDuration.HasValue) return (schedule.RemainingDuration, schedule.ActualDurationUnit);
        if (detailed.Task.Duration is not double duration) return (null, schedule.ActualDurationUnit);
        return (duration - duration * detailed.Task.PercentageComplete.GetValueOrDefault() / 100, schedule.DurationUnit);
    }

    private static void WritePredecessorLinks(XmlWriter writer, IReadOnlyList<MspdiPredecessor> predecessors, MspdiProjectOptions options)
    {
        foreach (var predecessor in predecessors)
        {
            writer.WriteStartElement("PredecessorLink", XmlNamespace);
            FieldInt(writer, "PredecessorUID", predecessor.UniqueId);
            FieldInt(writer, "Type", predecessor.Type);
            FieldBool(writer, "CrossProject", predecessor.CrossProject);
            Field(writer, "CrossProjectName", predecessor.CrossProjectName);
            Field(writer, "LinkLag", FormatTenthsOfMinutes(predecessor.Lag, predecessor.LagUnit, options, fallback: 0.1));
            FieldInt(writer, "LagFormat", predecessor.Lag == 0 ? MppTimeUnit.Days : predecessor.LagUnit);
            writer.WriteEndElement();
        }
    }

    private static void WriteTaskExtendedAttributes(XmlWriter writer, IReadOnlyDictionary<int, MspdiExtendedAttribute> attributes, MspdiProjectOptions options)
    {
        foreach (var (fieldId, value) in attributes)
        {
            writer.WriteStartElement("ExtendedAttribute", XmlNamespace);
            FieldInt(writer, "FieldID", fieldId);
            Field(writer, "Value", value.Duration is double amount && value.DurationUnit is int unit ? FormatDuration(amount, unit, options) : value.Text);
            FieldInt(writer, "DurationFormat", value.DurationUnit);
            writer.WriteEndElement();
        }
    }

    private static void WriteBaseline(XmlWriter writer, MspdiTask detailed, MspdiProjectOptions options)
    {
        var task = detailed.Task;
        if (task.BaselineStart == null && task.BaselineFinish == null && !(task.BaselineDuration is double baseline && baseline != 0))
            return;

        writer.WriteStartElement("Baseline", XmlNamespace);
        Field(writer, "Number", "0");
        FieldDate(writer, "Start", task.BaselineStart);
        FieldDate(writer, "Finish", task.BaselineFinish);
        if (task.BaselineDuration is double baselineDuration && baselineDuration != 0)
        {
            FieldDuration(writer, "Duration", baselineDuration, detailed.Schedule.BaselineDurationUnit, options);
            FieldInt(writer, "DurationFormat", detailed.Schedule.BaselineDurationUnit);
        }
        writer.WriteEndElement();
    }

    private static void WriteAssignments(XmlWriter writer, IReadOnlyList<MspdiTask> tasks, MspdiProjectOptions options)
    {
        writer.WriteStartElement("Assignments", XmlNamespace);
        foreach (var assignment in BuildSyntheticAssignments(tasks))
        {
            writer.WriteStartElement("Assignment", XmlNamespace);
            FieldInt(writer, "UID", assignment.UniqueId);
            FieldInt(writer, "TaskUID", assignment.TaskUniqueId);
            Field(writer, "ResourceUID", "-65535");
            FieldDouble(writer, "PercentWorkComplete", assignment.PercentWorkComplete);
            FieldDate(writer, "ActualFinish", assignment.ActualFinish);
            FieldDuration(writer, "ActualWork", assignment.ActualWork, assignment.DurationUnit, options);
            FieldDate(writer, "Finish", assignment.Finish);
            Field(writer, "HasFixedRateUnits", "1");
            Field(writer, "FixedMaterial", "0");
            FieldInt(writer, "LevelingDelayFormat", MppTimeUnit.Days);
            if (assignment.RemainingWork != 0)
                FieldDuration(writer, "RemainingWork", assignment.RemainingWork, assignment.DurationUnit, options);
            FieldDate(writer, "Start", assignment.Start);
            Field(writer, "Units", "1");
            FieldDuration(writer, "Work", assignment.Work, assignment.DurationUnit, options);
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }

    private static IEnumerable<ProjectedAssignment> BuildSyntheticAssignments(IReadOnlyList<MspdiTask> tasks)
    {
        int assignmentId = 0;
        foreach (var detailed in tasks)
        {
            var task = detailed.Task;
            double percent = task.PercentageComplete.GetValueOrDefault();
            if (percent == 0 || detailed.Flags.HasSourceAssignments) continue;

            double work = task.Duration.GetValueOrDefault();
            double actualWork = work * percent / 100;
            double remainingWork = work - actualWork;
            DateTime? actualFinish = percent == 100 ? task.ActualFinish ?? (work == 0 ? task.ActualStart : null) : null;

            yield return new ProjectedAssignment(
                ++assignmentId,
                task.UniqueID,
                percent,
                task.StartDate,
                task.EndDate,
                actualFinish,
                work,
                actualWork,
                remainingWork,
                detailed.Schedule.DurationUnit);
        }
    }

    private static void Field(XmlWriter writer, string name, string? value)
    {
        if (value != null) writer.WriteElementString(name, XmlNamespace, SanitizeXml(value));
    }

    // Drops characters that are illegal in XML 1.0 (C0 controls except tab/CR/LF, lone surrogates, U+FFFE/U+FFFF).
    // Matches the  writer for names; returns the same instance when nothing needs removing.
    internal static string SanitizeXml(string value)
    {
        int bad = IndexOfInvalidXmlChar(value, 0);
        if (bad < 0) return value;
        var builder = new StringBuilder(value.Length);
        int start = 0;
        while (bad >= 0)
        {
            builder.Append(value, start, bad - start);
            start = bad + 1;
            bad = IndexOfInvalidXmlChar(value, start);
        }
        return builder.Append(value, start, value.Length - start).ToString();
    }

    private static int IndexOfInvalidXmlChar(string value, int from)
    {
        for (int i = from; i < value.Length; i++)
        {
            char c = value[i];
            if (c >= 0x20 && c < 0xD800 || c is '\t' or '\n' or '\r' || c > 0xDFFF && c < 0xFFFE) continue;
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; continue; }
            return i;
        }
        return -1;
    }

    private static void FieldBool(XmlWriter writer, string name, bool value) =>
        writer.WriteElementString(name, XmlNamespace, value ? "1" : "0");

    private static void FieldInt(XmlWriter writer, string name, int value) =>
        writer.WriteElementString(name, XmlNamespace, value.ToString(CultureInfo.InvariantCulture));

    private static void FieldInt(XmlWriter writer, string name, int? value)
    {
        if (value.HasValue) FieldInt(writer, name, value.Value);
    }

    private static void FieldDouble(XmlWriter writer, string name, double? value)
    {
        if (value.HasValue) writer.WriteElementString(name, XmlNamespace, value.Value.ToString(CultureInfo.InvariantCulture));
    }

    private static void FieldDate(XmlWriter writer, string name, DateTime? value)
    {
        if (value.HasValue)
            writer.WriteElementString(name, XmlNamespace, value.Value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
    }

    private static void FieldDuration(XmlWriter writer, string name, double value, int unit, MspdiProjectOptions options) =>
        writer.WriteElementString(name, XmlNamespace, FormatDuration(value, unit, options));

    private static string? FormatSlack(double? value, int unit, MspdiProjectOptions options) =>
        value is double number && number != 0 ? FormatTenthsOfMinutes(number, unit, options) : null;

    private static string FormatTenthsOfMinutes(double value, int unit, MspdiProjectOptions options, double fallback = 1) =>
        ((long)(value * DurationUnits.Minutes(unit, options.MinutesPerDay, options.MinutesPerWeek, options.DaysPerMonth, fallback) * 10))
            .ToString(CultureInfo.InvariantCulture);

    private static string FormatDuration(double value, int unit, MspdiProjectOptions options)
    {
        double minutesPerUnit = DurationUnits.Minutes(unit, options.MinutesPerDay, options.MinutesPerWeek, options.DaysPerMonth);
        long seconds = checked((long)Math.Floor(value * minutesPerUnit * 60 + 0.5));
        long magnitude = Math.Abs(seconds);
        long hours = magnitude / 3600;
        long minutes = magnitude / 60 % 60;
        long remainder = magnitude % 60;
        if (seconds >= 0) return $"PT{hours}H{minutes}M{remainder}S";
        if (hours > 0) return $"PT-{hours}H{minutes}M{remainder}S";
        if (minutes > 0) return $"PT{hours}H-{minutes}M{remainder}S";
        if (remainder > 0) return $"PT{hours}H{minutes}M-{remainder}S";
        return "PT0H0M0S";
    }
}
