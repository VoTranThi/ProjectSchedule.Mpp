# ProjectSchedule.Mpp

A .NET 10 reader for Microsoft Project binary `.mpp` files. It parses the OLE
compound-document container and projects the task schedule into plain CLR
objects. `ProjectSchedule.Mpp` is a read-only parsing library; it never modifies the
source file. The project compiles to the assembly **`ProjectSchedule.Mpp`** (v1.0.0).

This project was previously named `Mpp.Native`, with assembly and namespace
`Mpp`. Update project references and `using` directives when migrating;
the renamed assembly is not binary-compatible with callers of the old name.

## What it reads

- A single `.mpp` binary file (Microsoft Project format, `MSProject.MPP14`
  container signature). Version numbers in the 14/16 range are recognized and
  use the matching field layout.
- Two projections of the same schedule:
  - `GetTasks` — a lightweight Gantt view: tasks (name, start/end, duration,
    progress, WBS, parent/outline, responsibility, dates) plus task links
    (predecessor/successor relations).
  - `ReadMspdiTasks` — a detailed view on a `MspdiTask` model that also carries
    flags (summary, manual, milestone, critical, active, …), schedule metrics
    (slack, variance, early/late dates, stop/resume), metadata (GUID, outline,
    constraint type/date, priority, subproject, extended attributes) and
    predecessors.

## API

```csharp
using ProjectSchedule.Mpp;

// Lightweight Gantt view.
(List<GanttTask> tasks, List<GanttLink> links) = ProjectFileProcessor.GetTasks(@"plan.mpp");

// Detailed Mspdi view.
IReadOnlyList<MspdiTask> details = ProjectFileProcessor.ReadMspdiTasks(@"plan.mpp");
```

Both entry points are static and take a path to the `.mpp` file. `GetTasks`
validates the `.mpp` extension first; `ReadMspdiTasks` reads the container
directly.

### GetTasks example

```csharp
var (tasks, links) = ProjectFileProcessor.GetTasks(@"C:\projects\build.mpp");

foreach (var t in tasks)
    Console.WriteLine($"[{t.Id}] {t.Name}  {t.StartDate:yyyy-MM-dd} -> {t.EndDate:yyyy-MM-dd}  {t.Duration?.ToString("F1")}d");

foreach (var l in links)
    Console.WriteLine($"{l.Source} -> {l.Target}  ({l.LinkType})");
```

### ReadMspdiTasks example

```csharp
var details = ProjectFileProcessor.ReadMspdiTasks(@"C:\projects\build.mpp");

foreach (var d in details)
    Console.WriteLine(
        $"{d.Task.Name} | summary={d.Summary} milestone={d.Milestone} " +
        $"critical={d.Critical} total-slack={d.TotalSlack?.ToString("F1")}d");
```

## Supported inputs

- **Format:** binary Microsoft Project files with the `MSProject.MPP14`
  container signature (version 14 and the matching 16-style field layout).
- **Extension:** `.mpp` (case-insensitive). `GetTasks` rejects any other
  extension with `ArgumentException`. Files with no extension are also rejected.
- **File size:** the compound document and each OLE stream are capped at
  **128 MiB**. Larger files are rejected with `InvalidDataException`.

## Protection limitation

Files that carry the **protected-stream flag** (encrypted/password-protected
MPP14 projects) are **not supported**. They are rejected with
`NotSupportedException` — the protected payload is outside what this reader can
parse. Unprotected files are read normally.

## Errors

- `ArgumentException` — missing or unsupported file extension. Raised by
  `GetTasks` (the only entry point that validates the `.mpp` extension);
  `ReadMspdiTasks` reads the container directly and does not perform this
  check, so it may instead fail on invalid input via the parsing errors below.
- `NotSupportedException` — not an `MSProject.MPP14` project, a protected
  MPP14 file, or a calendar recurrence that cannot be evaluated for variance
  (unrecognized recurrence type, invalid calendar parent chain, or a lookup on
  or after the start of an open-ended Single/Daily-1 exception — see below).
- `InvalidDataException` — malformed, truncated, or corrupt OLE structure
  (missing streams, bad FAT/sector chains, invalid headers, over-size input,
  duplicate OLE stream names, duplicate task unique IDs).

## Calendar exceptions without an end date

A Single exception, or a Daily exception with frequency 1, may have no end
date ( keeps it as one ordinary exception with a null end). Dates before
its start, and elapsed durations, compute normally; a work-duration lookup on
or after its start — including through a parent calendar — throws
`NotSupportedException` ( throws a NullReferenceException there).

## Source layout

- `CompoundFile.cs` / `Bytes.cs` — OLE container and byte primitives;
  `NotesReader.cs` — RTF notes (`RtfTextExtractor` is nested inside it).
- `Props.cs`, `CustomFieldRegistry.cs`, `FieldMap.cs`, `FixedTable.cs`,
  `Variables.cs` — project properties and record tables (split out of the
  former `MppRecords.cs`, which no longer exists); `StreamTables.cs` loads the
  Fixed+Var stream pairs; `ProjectTimeScale.cs` reads
  MinutesPerDay/Week/DaysPerMonth from Props once.
- `TaskDecoder.cs` / `TaskRow.cs` (with `RelationRow`) — task row decoding;
  `MppReader.cs` uses the internal `TaskDetailLevel` enum (`ReadGantt` /
  `ReadMspdi` are the projections; `Read()` / `ReadDetailed(bool)` are kept
  for tests).
- `MppCalendars.cs` — calendars and exceptions (`RecurrencePattern`,
  `TryBuildCalendar`, `NormalizeExceptions`, `ExpandDaily` /
  `ExpandWeekly` / `ExpandMonthlyAbsolute` / `ExpandMonthlyRelative` /
  `ExpandYearlyAbsolute` / `ExpandYearlyRelative`).
- `ProjectedMspdiWriter.cs` — MSPDI XML projection; string fields are
  sanitized of XML-1.0-invalid characters (`SanitizeXml`) instead of throwing.
  The fallback `RemainingDuration` is written with `DurationUnit`, a stored
  one with `ActualDurationUnit`. Calendar time ranges ending exactly at
  24:00 keep end = 86400 seconds rather than wrapping to 0.
- `ProjectFileProcessor.cs` — static entry points (`GetTasks`,
  `ReadMspdiTasks`).

## Notes

- The library targets `net10.0` (`ProjectSchedule.Mpp.csproj`).
- It only reads; it does not write or patch `.mpp` files. The companion
  `ProjectedMspdiWriter` can emit an MSPDI XML projection from
  `MspdiTask` lists.
