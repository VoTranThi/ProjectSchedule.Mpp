namespace ProjectSchedule.Mpp;

internal static class SlackCalculator
{
    public static void EnrichMspdiMetrics(
        List<TaskRow> rows,
        HashSet<int> assignedTasks,
        MppCalendars calendars,
        Values values)
    {
        foreach (var row in rows)
        {
            var detail = row.Mspdi!;
            var schedule = detail.Schedule;
            var metadata = detail.Metadata;
            detail.Flags.HasSourceAssignments = assignedTasks.Contains(row.Task.UniqueID);
            if (!calendars.HasCalendar(metadata.CalendarUniqueId)) metadata.CalendarUniqueId = null;

            if (row.Task.Duration != null)
            {
                if (schedule.StartSlack == null)
                {
                    schedule.StartSlack = ScheduleSlack(detail, calendars, schedule.EarlyStart, schedule.LateStart);
                    schedule.StartSlackUnit = schedule.DurationUnit;
                }
                if (schedule.FinishSlack == null)
                {
                    schedule.FinishSlack = ScheduleSlack(detail, calendars, schedule.EarlyFinish, schedule.LateFinish);
                    schedule.FinishSlackUnit = schedule.DurationUnit;
                }
                values.UpdateTotalSlackAndCritical(detail, schedule.DurationUnit);
            }

            schedule.StartVariance = calendars.Variance(metadata.CalendarUniqueId, row.Task.BaselineStart, row.Task.StartDate);
            schedule.FinishVariance = calendars.Variance(metadata.CalendarUniqueId, row.Task.BaselineFinish, row.Task.EndDate);
        }
    }

    // As-late-as-possible tasks have no start/finish slack; otherwise it is the work duration between early and late dates.
    private static double? ScheduleSlack(MspdiTask detail, MppCalendars calendars, DateTime? early, DateTime? late) =>
        detail.Metadata.ConstraintType == MppConstraint.AsLateAsPossible
            ? 0
            : calendars.WorkDuration(detail.Metadata.CalendarUniqueId, early, late, detail.Schedule.DurationUnit);

    private static bool IsAsLateAsPossible(MspdiTask task) => task.Metadata.ConstraintType == MppConstraint.AsLateAsPossible;
    private static DateTime? EffectiveStart(MspdiTask task) => IsAsLateAsPossible(task) ? task.Schedule.LateStart : task.Schedule.EarlyStart;
    private static DateTime? EffectiveFinish(MspdiTask task) => IsAsLateAsPossible(task) ? task.Schedule.LateFinish : task.Schedule.EarlyFinish;

    public static void ComputeFreeSlack(
        List<TaskRow> rows,
        Dictionary<int, TaskRow> byUid,
        List<RelationRow> relations,
        MppCalendars calendars,
        Values values)
    {
        var outgoing = relations.Where(relation => byUid[relation.TargetUid].Task.ActualFinish == null)
            .GroupBy(relation => relation.SourceUid)
            .ToDictionary(group => group.Key, group => group.ToList());
        var parentsWithActiveChildSuccessor = rows
            .Where(child => child.Task.Parent.HasValue && outgoing.ContainsKey(child.Task.UniqueID))
            .Select(child => child.Task.Parent!.Value)
            .ToHashSet();

        foreach (var row in rows.Where(row => row.Mspdi!.Schedule.FreeSlack == null))
        {
            var task = row.Mspdi!;
            var schedule = task.Schedule;
            if (row.Task.ActualFinish != null)
            {
                schedule.FreeSlack = 0;
                schedule.FreeSlackUnit = schedule.DurationUnit;
            }
            else if (task.Flags.Summary)
            {
                ComputeSummaryFreeSlack(row, parentsWithActiveChildSuccessor, calendars);
            }
            else if (outgoing.TryGetValue(row.Task.UniqueID, out var successors))
            {
                ComputeLeafFreeSlack(row, successors, byUid, calendars, values);
            }
            else if (schedule.TotalSlack is double slack)
            {
                schedule.FreeSlack = Math.Max(0, slack);
                schedule.FreeSlackUnit = schedule.TotalSlackUnit;
            }
        }
    }

    private static void ComputeSummaryFreeSlack(
        TaskRow row,
        HashSet<int> parentsWithActiveChildSuccessor,
        MppCalendars calendars)
    {
        var task = row.Mspdi!;
        var schedule = task.Schedule;
        bool hasActiveChildSuccessor = parentsWithActiveChildSuccessor.Contains(row.Task.UniqueID);
        double? summarySlack = hasActiveChildSuccessor
            ? calendars.WorkDuration(task.Metadata.CalendarUniqueId, schedule.EarlyFinish, schedule.EarlyStart, MppTimeUnit.Hours) ?? 0
            : null;
        if (summarySlack is >= 0)
        {
            schedule.FreeSlack = summarySlack;
            schedule.FreeSlackUnit = MppTimeUnit.Hours;
        }
        else if (schedule.TotalSlack is double fallback)
        {
            schedule.FreeSlack = Math.Max(0, fallback);
            schedule.FreeSlackUnit = schedule.TotalSlackUnit;
        }
    }

    private static void ComputeLeafFreeSlack(
        TaskRow row,
        List<RelationRow> successors,
        Dictionary<int, TaskRow> byUid,
        MppCalendars calendars,
        Values values)
    {
        var task = row.Mspdi!;
        var schedule = task.Schedule;
        int unit = row.Task.Duration == null ? MppTimeUnit.Hours : schedule.DurationUnit;
        double? best = null;
        foreach (var relation in successors)
        {
            var successor = byUid[relation.TargetUid].Mspdi!;
            DateTime? from = relation.Type is MppRelationType.FinishFinish or MppRelationType.FinishStart
                ? EffectiveFinish(task)
                : EffectiveStart(task);
            DateTime? to = relation.Type is MppRelationType.FinishFinish or MppRelationType.StartFinish
                ? EffectiveFinish(successor)
                : EffectiveStart(successor);

            double variance = calendars.WorkDuration(task.Metadata.CalendarUniqueId, from, to, unit) ?? 0;
            double lag = relation.Lag == 0 ? 0 : relation.Unit == MppTimeUnit.Percent
                ? (row.Task.Duration ?? throw new InvalidDataException("Percentage lag requires predecessor duration.")) * relation.Lag / 100
                : values.ConvertDuration(relation.Lag, relation.Unit, unit);
            double candidate = variance - lag;
            best = best == null ? candidate : Math.Min(best.Value, candidate);
        }
        if (best is double free)
        {
            schedule.FreeSlack = Math.Max(0, free);
            schedule.FreeSlackUnit = unit;
        }
    }
}
