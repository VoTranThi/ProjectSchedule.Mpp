namespace ProjectSchedule.Mpp;

internal static class MppStreams
{
    public const string CompObj = "\u0001CompObj";
    public const string RootProps14 = "Props14";
    public const string ProjectDir = "   114/";
    public const string TaskDir = ProjectDir + "TBkndTask/";
    public const string AssignmentDir = ProjectDir + "TBkndAssn/";
    public const string ConstraintDir = ProjectDir + "TBkndCons/";
    public const string CalendarDir = ProjectDir + "TBkndCal/";
    public const string OutlineCodeDir = ProjectDir + "TBkndOutlCode/";
}

internal static class MppSignatures
{
    public const uint FixedMetaMagic = 0xfadfadbaU;
    public const int FieldPrefixMask = unchecked((int)0xffff0000);
    public const int FieldKeyMask = 0xffff;
    public const int TaskFieldPrefix = 0x0b400000;
    public const int AssignmentFieldPrefix = 0x0f400000;
    public const int UnsetFieldOffset = 65535;
    public const int UnsetDateDays = 65535;
    public const int PlaceholderRecordLength = 16;
    public const int CustomTextSentinelLength = 512;
    public const int LookupTextTag = 1793;
    public const int LookupAltTag = 1025;
}

internal static class ProjectProp
{
    public const int TaskDescriptors = 0x20014;
    public const int TaskDescriptorsAlt = 0x3000014;
    public const int AssignmentDescriptors = 0x20017;
    public const int AssignmentDescriptorsAlt = 0x3000017;
    public const int TaskFieldAliases = 0x04400001;
    public const int ProtectedStreamFlag = 893386752;
    public const int DefaultCalendarName = 37748750;
    public const int CriticalSlackLimitDays = 37748756;
    public const int DefaultUnits = 37748757;
    public const int MinutesPerDay = 37748765;
    public const int MinutesPerWeek = 37748766;
    public const int DefaultCalendarHours = 37753736;
    public const int DaysPerMonth = 37753743;
}

internal static class TaskField
{
    public const int Name = 14;
    public const int Notes = 15;
    public const int Wbs = 16;
    public const int ConstraintType = 17;
    public const int ConstraintDate = 18;
    public const int LevelingDelay = 20;
    public const int FreeSlack = 21;
    public const int Id = 23;
    public const int Priority = 25;
    public const int SubprojectFile = 26;
    public const int BaselineEstimatedDuration = 27;
    public const int ActualDuration = 28;
    public const int Duration = 29;
    public const int RemainingDuration = 31;
    public const int PercentComplete = 32;
    public const int PercentWorkComplete = 33;
    public const int Start = 35;
    public const int Finish = 36;
    public const int EarlyStart = 37;
    public const int EarlyFinish = 38;
    public const int LateStart = 39;
    public const int LateFinish = 40;
    public const int ActualStart = 41;
    public const int ActualFinish = 42;
    public const int BaselineEstimatedStart = 43;
    public const int BaselineEstimatedFinish = 44;
    public const int UniqueId = 86;
    public const int CreateDate = 93;
    public const int Resume = 99;
    public const int Stop = 100;
    public const int TaskType = 128;
    public const int LevelingDelayUnit = 178;
    public const int BaselineDurationUnit = 179;
    public const int DurationUnits = 181;
    public const int FixedCostAccrual = 200;
    public const int OverAllocated = 225;
    public const int SubprojectReadOnly = 246;
    public const int OutlineLevel = 249;
    public const int SubprojectTaskId = 255;
    public const int CalendarUniqueId = 401;
    public const int StartSlack = 438;
    public const int FinishSlack = 439;
    public const int PhysicalPercentComplete = 1119;
    public const int EarnedValueMethod = 1122;
    public const int Guid = 1143;
    public const int ManualStart = 1283;
    public const int ManualFinish = 1284;
    public const int StartText = 1285;
    public const int FinishText = 1286;
    public const int DurationText = 1287;
    public const int ManualDuration = 1288;
    public const int ManualDurationUnit = 1289;
    public const int BaselineStart = 1299;
    public const int BaselineFinish = 1300;
    public const int BaselineDuration = 1301;
}

internal static class MppTimeUnit
{
    public const int Minutes = 3;
    public const int ElapsedMinutes = 4;
    public const int Hours = 5;
    public const int ElapsedHours = 6;
    public const int Days = 7;
    public const int ElapsedDays = 8;
    public const int Weeks = 9;
    public const int ElapsedWeeks = 10;
    public const int Months = 11;
    public const int ElapsedMonths = 12;
    public const int Percent = 19;
    public const int ElapsedPercent = 20;
    public const int ProjectDefault = 21;
    public const int UnitMask = 31;
    public const int EstimatedFlag = 32;
}

internal static class MppConstraint
{
    public const int AsLateAsPossible = 1;
    public const int StartNoLaterThan = 5;
    public const int FinishNoLaterThan = 7;
}

internal static class MppRelationType
{
    public const int FinishFinish = 0;
    public const int FinishStart = 1;
    public const int StartFinish = 2;
    public const int StartStart = 3;
}

internal static class OleFormat
{
    public const int HeaderSize = 512;
    public const int HeaderDifatOffset = 76;
    public const int HeaderDifatSize = 436;
    public const int ByteOrderLittleEndian = 65534;
    public const int MiniSectorShift = 6;
    public const int MiniSectorSize = 64;
    public const int MiniStreamCutoff = 4096;
    public const int DirectoryEntrySize = 128;
    public const byte DirectoryStorageType = 1;
    public const byte DirectoryStreamType = 2;
    public const byte DirectoryRootType = 5;
    public const int FreeSector = -1;
    public const int EndOfChain = -2;
}

internal static class MppTableLayout
{
    public const int PropsHeaderSize = 16;
    public const int PropsEntryStride = 12;
    public const int FieldDescriptorStride = 28;
    public const int FixedMetaHeaderSize = 16;
    public const int VarMetaHeaderSize = 24;
    public const int VarMetaEntryStride = 12;
    public const int DefaultFixedMetaStride = 10;
    public const int TaskFixedMetaStride = 47;
    public const int AssignmentFixedMetaStride = 34;
    public const int CalendarNameVarKey = 1;
    public const int CalendarHoursVarKey = 8;
    public const int OutlineCodeValueVarKey = 22;
}

internal readonly record struct VersionedFlag(int V14Offset, int V14Mask, int V16Offset, int V16Mask);

internal static class TaskMetaFlags
{
    public const int SecondMetaFlagsOffset = 8;
    public const int V14ManualMask = 8;
    public const int V16ManualMask = 128;
    public const int V14ActiveMask = 4;
    public const int V16ActiveMask = 64;
    public const int RecurringOffset = 40;
    public const int RecurringValue = 2;

    public static readonly VersionedFlag Milestone = new(8, 32, 10, 2);
    public static readonly VersionedFlag EffortDriven = new(11, 16, 13, 8);
    public static readonly VersionedFlag LevelAssignments = new(13, 4, 16, 4);
    public static readonly VersionedFlag LevelingCanSplit = new(13, 2, 16, 2);
    public static readonly VersionedFlag IgnoreResourceCalendar = new(10, 2, 17, 32);
    public static readonly VersionedFlag HideBar = new(10, 128, 12, 128);
    public static readonly VersionedFlag Rollup = new(10, 8, 12, 4);
}
