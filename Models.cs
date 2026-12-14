namespace ProjectSchedule.Mpp;

public class GanttTask
{
    public int Id { get; set; }
    public int UniqueID { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string Name { get; set; } = "";
    public double? Progress { get; set; }
    public double? Duration { get; set; }
    public int? SortOrder { get; set; }
    public int? Parent { get; set; }
    public string? WBS { get; set; }
    public DateTime? ActualStart { get; set; }
    public DateTime? ActualFinish { get; set; }
    public double? ActualDuration { get; set; }
    public DateTime? BaselineStart { get; set; }
    public DateTime? BaselineFinish { get; set; }
    public double? BaselineDuration { get; set; }
    public double? PercentageComplete { get; set; }
    public string? Notes { get; set; }
    public string Responsibility { get; set; } = "";
}

public class GanttLink
{
    public int? Id { get; set; }
    public int? Source { get; set; }
    public int? Target { get; set; }
    public string? LinkType { get; set; } = "";
}
public sealed class MspdiTaskFlags
{
    public bool HasSourceAssignments { get; internal set; }
    public bool HasName { get; internal set; }
    public bool IsNull { get; internal set; }
    public bool Summary { get; internal set; }
    public bool Manual { get; internal set; }
    public bool Active { get; internal set; }
    public bool Milestone { get; internal set; }
    public bool EffortDriven { get; internal set; }
    public bool LevelAssignments { get; internal set; }
    public bool LevelingCanSplit { get; internal set; }
    public bool IgnoreResourceCalendar { get; internal set; }
    public bool HideBar { get; internal set; }
    public bool Rollup { get; internal set; }
    public bool Estimated { get; internal set; }
    public bool Recurring { get; internal set; }
    public bool OverAllocated { get; internal set; }
    public bool SubprojectReadOnly { get; internal set; }
    public bool Critical { get; internal set; }
}

public sealed class MspdiScheduleMetrics
{
    public DateTime? Stop { get; internal set; }
    public DateTime? Resume { get; internal set; }
    public double? LevelingDelay { get; internal set; }
    public int LevelingDelayUnit { get; internal set; } = MppTimeUnit.Days;
    public long? StartVariance { get; internal set; }
    public long? FinishVariance { get; internal set; }
    public int StartSlackUnit { get; internal set; } = MppTimeUnit.Days;
    public int FinishSlackUnit { get; internal set; } = MppTimeUnit.Days;
    public int TotalSlackUnit { get; internal set; } = MppTimeUnit.Days;
    public int FreeSlackUnit { get; internal set; } = MppTimeUnit.Days;
    public double? StartSlack { get; internal set; }
    public double? FinishSlack { get; internal set; }
    public double? FreeSlack { get; internal set; }
    public double? TotalSlack { get; internal set; }
    public string? StartText { get; internal set; }
    public string? FinishText { get; internal set; }
    public string? DurationText { get; internal set; }
    public int DurationUnit { get; internal set; } = MppTimeUnit.Days;
    public int ActualDurationUnit { get; internal set; } = MppTimeUnit.Days;
    public double? RemainingDuration { get; internal set; }
    public int BaselineDurationUnit { get; internal set; } = MppTimeUnit.Days;
    public DateTime? CreateDate { get; internal set; }
    public DateTime? EarlyStart { get; internal set; }
    public DateTime? EarlyFinish { get; internal set; }
    public DateTime? LateStart { get; internal set; }
    public DateTime? LateFinish { get; internal set; }
}

public sealed class MspdiTaskMetadata
{
    public Guid? Guid { get; internal set; }
    public int OutlineLevel { get; internal set; }
    public string? OutlineNumber { get; internal set; }
    public int TaskType { get; internal set; }
    public int FixedCostAccrual { get; internal set; } = 3;
    public int PhysicalPercentComplete { get; internal set; }
    public int EarnedValueMethod { get; internal set; }
    public int? CalendarUniqueId { get; internal set; }
    public int? Priority { get; internal set; }
    public int? ConstraintType { get; internal set; }
    public DateTime? ConstraintDate { get; internal set; }
    public int? PercentWorkComplete { get; internal set; }
    public int? SubprojectTaskId { get; internal set; }
    public string? SubprojectFile { get; internal set; }
}

public sealed class MspdiTask
{
    public GanttTask Task { get; } = new();
    public MspdiTaskFlags Flags { get; } = new();
    public MspdiScheduleMetrics Schedule { get; } = new();
    public MspdiTaskMetadata Metadata { get; } = new();

    public bool HasSourceAssignments { get => Flags.HasSourceAssignments; internal set => Flags.HasSourceAssignments = value; }
    public bool HasName { get => Flags.HasName; internal set => Flags.HasName = value; }
    public bool IsNull { get => Flags.IsNull; internal set => Flags.IsNull = value; }
    public Guid? Guid { get => Metadata.Guid; internal set => Metadata.Guid = value; }
    public int OutlineLevel { get => Metadata.OutlineLevel; internal set => Metadata.OutlineLevel = value; }
    public string? OutlineNumber { get => Metadata.OutlineNumber; internal set => Metadata.OutlineNumber = value; }
    public bool Summary { get => Flags.Summary; internal set => Flags.Summary = value; }
    public bool Manual { get => Flags.Manual; internal set => Flags.Manual = value; }
    public bool Active { get => Flags.Active; internal set => Flags.Active = value; }
    public bool Milestone { get => Flags.Milestone; internal set => Flags.Milestone = value; }
    public bool EffortDriven { get => Flags.EffortDriven; internal set => Flags.EffortDriven = value; }
    public bool LevelAssignments { get => Flags.LevelAssignments; internal set => Flags.LevelAssignments = value; }
    public bool LevelingCanSplit { get => Flags.LevelingCanSplit; internal set => Flags.LevelingCanSplit = value; }
    public bool IgnoreResourceCalendar { get => Flags.IgnoreResourceCalendar; internal set => Flags.IgnoreResourceCalendar = value; }
    public bool HideBar { get => Flags.HideBar; internal set => Flags.HideBar = value; }
    public bool Rollup { get => Flags.Rollup; internal set => Flags.Rollup = value; }
    public bool Estimated { get => Flags.Estimated; internal set => Flags.Estimated = value; }
    public bool Recurring { get => Flags.Recurring; internal set => Flags.Recurring = value; }
    public bool OverAllocated { get => Flags.OverAllocated; internal set => Flags.OverAllocated = value; }
    public bool SubprojectReadOnly { get => Flags.SubprojectReadOnly; internal set => Flags.SubprojectReadOnly = value; }
    public int TaskType { get => Metadata.TaskType; internal set => Metadata.TaskType = value; }
    public int FixedCostAccrual { get => Metadata.FixedCostAccrual; internal set => Metadata.FixedCostAccrual = value; }
    public int PhysicalPercentComplete { get => Metadata.PhysicalPercentComplete; internal set => Metadata.PhysicalPercentComplete = value; }
    public int EarnedValueMethod { get => Metadata.EarnedValueMethod; internal set => Metadata.EarnedValueMethod = value; }
    public DateTime? Stop { get => Schedule.Stop; internal set => Schedule.Stop = value; }
    public DateTime? Resume { get => Schedule.Resume; internal set => Schedule.Resume = value; }
    public int? CalendarUniqueId { get => Metadata.CalendarUniqueId; internal set => Metadata.CalendarUniqueId = value; }
    public double? LevelingDelay { get => Schedule.LevelingDelay; internal set => Schedule.LevelingDelay = value; }
    public long? StartVariance { get => Schedule.StartVariance; internal set => Schedule.StartVariance = value; }
    public long? FinishVariance { get => Schedule.FinishVariance; internal set => Schedule.FinishVariance = value; }
    public int StartSlackUnit { get => Schedule.StartSlackUnit; internal set => Schedule.StartSlackUnit = value; }
    public int FinishSlackUnit { get => Schedule.FinishSlackUnit; internal set => Schedule.FinishSlackUnit = value; }
    public int TotalSlackUnit { get => Schedule.TotalSlackUnit; internal set => Schedule.TotalSlackUnit = value; }
    public int FreeSlackUnit { get => Schedule.FreeSlackUnit; internal set => Schedule.FreeSlackUnit = value; }
    public double? StartSlack { get => Schedule.StartSlack; internal set => Schedule.StartSlack = value; }
    public double? FinishSlack { get => Schedule.FinishSlack; internal set => Schedule.FinishSlack = value; }
    public double? FreeSlack { get => Schedule.FreeSlack; internal set => Schedule.FreeSlack = value; }
    public double? TotalSlack { get => Schedule.TotalSlack; internal set => Schedule.TotalSlack = value; }
    public bool Critical { get => Flags.Critical; internal set => Flags.Critical = value; }
    public int LevelingDelayUnit { get => Schedule.LevelingDelayUnit; internal set => Schedule.LevelingDelayUnit = value; }
    public string? StartText { get => Schedule.StartText; internal set => Schedule.StartText = value; }
    public string? FinishText { get => Schedule.FinishText; internal set => Schedule.FinishText = value; }
    public string? DurationText { get => Schedule.DurationText; internal set => Schedule.DurationText = value; }
    public int DurationUnit { get => Schedule.DurationUnit; internal set => Schedule.DurationUnit = value; }
    public int ActualDurationUnit { get => Schedule.ActualDurationUnit; internal set => Schedule.ActualDurationUnit = value; }
    public double? RemainingDuration { get => Schedule.RemainingDuration; internal set => Schedule.RemainingDuration = value; }
    public int BaselineDurationUnit { get => Schedule.BaselineDurationUnit; internal set => Schedule.BaselineDurationUnit = value; }
    public int? Priority { get => Metadata.Priority; internal set => Metadata.Priority = value; }
    public int? ConstraintType { get => Metadata.ConstraintType; internal set => Metadata.ConstraintType = value; }
    public DateTime? ConstraintDate { get => Metadata.ConstraintDate; internal set => Metadata.ConstraintDate = value; }
    public DateTime? CreateDate { get => Schedule.CreateDate; internal set => Schedule.CreateDate = value; }
    public DateTime? EarlyStart { get => Schedule.EarlyStart; internal set => Schedule.EarlyStart = value; }
    public DateTime? EarlyFinish { get => Schedule.EarlyFinish; internal set => Schedule.EarlyFinish = value; }
    public DateTime? LateStart { get => Schedule.LateStart; internal set => Schedule.LateStart = value; }
    public DateTime? LateFinish { get => Schedule.LateFinish; internal set => Schedule.LateFinish = value; }
    public int? PercentWorkComplete { get => Metadata.PercentWorkComplete; internal set => Metadata.PercentWorkComplete = value; }
    public int? SubprojectTaskId { get => Metadata.SubprojectTaskId; internal set => Metadata.SubprojectTaskId = value; }
    public string? SubprojectFile { get => Metadata.SubprojectFile; internal set => Metadata.SubprojectFile = value; }
    public IReadOnlyList<MspdiPredecessor> Predecessors => predecessors;
    public IReadOnlyDictionary<int, MspdiExtendedAttribute> ExtendedAttributes => extendedAttributes;
    private readonly SortedDictionary<int, MspdiExtendedAttribute> extendedAttributes = [];
    private readonly List<MspdiPredecessor> predecessors = [];
    internal void SetExtendedAttribute(int fieldId, MspdiExtendedAttribute value) => extendedAttributes[fieldId] = value;
    internal void AddPredecessor(MspdiPredecessor predecessor) => predecessors.Add(predecessor);
}





public sealed record MspdiPredecessor(int UniqueId, int Type, double Lag, int LagUnit, bool CrossProject, string? CrossProjectName);



public sealed record MspdiExtendedAttribute(string? Text, double? Duration, int? DurationUnit);

public sealed record MspdiProjectOptions
{
    public static MspdiProjectOptions Default { get; } = new();

    public int SaveVersion { get; init; } = 14;
    public string Name { get; init; } = "project.xml";
    public string Title { get; init; } = "Project1";
    public bool ScheduleFromStart { get; init; } = true;
    public int FYStartDate { get; init; } = 1;
    public int CriticalSlackLimit { get; init; }
    public int CurrencyDigits { get; init; } = 2;
    public string CurrencySymbol { get; init; } = "$";
    public int CurrencySymbolPosition { get; init; }
    public int CalendarUid { get; init; } = 1;
    public string DefaultStartTime { get; init; } = "08:00:00";
    public int MinutesPerDay { get; init; } = 480;
    public int MinutesPerWeek { get; init; } = 2400;
    public int DaysPerMonth { get; init; } = 20;
    public int DefaultTaskType { get; init; }
    public int DefaultFixedCostAccrual { get; init; } = 2;
    public int DurationFormat { get; init; } = 7;
    public int WorkFormat { get; init; } = 2;
    public bool EditableActualCosts { get; init; }
    public bool HonorConstraints { get; init; }
    public int EarnedValueMethod { get; init; }
    public bool InsertedProjectsLikeSummary { get; init; }
    public bool MultipleCriticalPaths { get; init; }
    public bool NewTasksEffortDriven { get; init; }
    public bool NewTasksEstimated { get; init; } = true;
    public bool SplitsInProgressTasks { get; init; }
    public bool SpreadActualCost { get; init; }
    public bool SpreadPercentComplete { get; init; }
    public bool TaskUpdatesResource { get; init; } = true;
    public int FiscalYearStart { get; init; }
    public int WeekStartDay { get; init; } = 1;
    public bool MoveCompletedEndsBack { get; init; }
    public bool MoveRemainingStartsBack { get; init; }
    public bool MoveRemainingStartsForward { get; init; }
    public bool MoveCompletedEndsForward { get; init; }
    public int BaselineForEarnedValue { get; init; }
    public bool AutoAddNewResourcesAndTasks { get; init; } = true;
    public int MicrosoftProjectServerUrl { get; init; } = 1;
    public bool Autolink { get; init; } = true;
    public int NewTaskStartDate { get; init; }
    public bool NewTasksAreManual { get; init; } = true;
    public int DefaultTaskEVMethod { get; init; }
    public bool ProjectExternallyEdited { get; init; }
    public bool ActualsInSync { get; init; }
    public bool RemoveFileProperties { get; init; }
    public bool AdminProject { get; init; }
}




