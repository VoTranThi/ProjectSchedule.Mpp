using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal sealed class MppReader
{
    private readonly Func<string, byte[]?> getStream;
    private readonly int version;
    private readonly Props projectProps;
    private readonly FieldMap map;
    private readonly Values values;
    private readonly TaskDecoder decoder;
    private readonly Variables vars;
    private readonly FixedTable first, second;

    private byte[] ReadStream(string path) =>
        getStream(path) ?? throw new InvalidDataException("Missing OLE stream: " + path);

    internal MppReader(Func<string, byte[]?> getStream, int version)
    {
        this.getStream = getStream;
        this.version = version;
        projectProps = new Props(ReadStream(MppStreams.ProjectDir + "Props"));
        values = new(projectProps);
        map = new(projectProps);
        int responsibility = Values.ResponsibilityKey(new Props(getStream(MppStreams.TaskDir + "Props")));
        var lookup = new Lookup(getStream);
        vars = StreamTables.ReadVariables(ReadStream, MppStreams.TaskDir);
        first = StreamTables.ReadFixed(ReadStream, MppStreams.TaskDir, "Fixed", MppTableLayout.TaskFixedMetaStride);
        var meta = ReadStream(MppStreams.TaskDir + "Fixed2Meta");
        second = new(meta, ReadStream(MppStreams.TaskDir + "Fixed2Data"), FixedTable.SecondStride(meta, first.Count));
        decoder = new(map, values, lookup, vars, first, second, version, responsibility);
    }

    internal SortedDictionary<int, int?> SelectRecords()
    {
        var selected = new SortedDictionary<int, int?>();
        int uidOffset = map.Fixed(TaskField.UniqueId).Offset;
        if (uidOffset < 0) throw new InvalidDataException("Task UID field missing.");
        for (int i = first.Count - 1; i >= 3; i--)
        {
            var data = first.Record(i, map.MaxFixed);
            if (data.Length < 2 || second.Record(i).Length == 0) continue;
            int flags = I32(first.Meta(i), 0);
            if ((flags & 2) != 0) { selected.TryAdd(U16(data, 0), null); continue; }
            if (data.Length == MppSignatures.PlaceholderRecordLength) { selected.TryAdd(I32(data, 0), i); continue; }
            if (data.Length * 100L <= 75L * map.MaxFixed || data.Length < uidOffset + 4) continue;
            int uid = I32(data, uidOffset);
            if (!selected.ContainsKey(uid) || (vars.Has(uid) && (flags & 4) == 0)) selected[uid] = i;
        }
        return selected;
    }

    private enum TaskDetailLevel
    {
        Basic,
        Detailed
    }

    public (List<GanttTask>, List<GanttLink>) Read() => ReadGantt();

    public (List<GanttTask>, List<GanttLink>) ReadGantt()
    {
        var (rows, byUid, relations) = ReadBaseSchedule(TaskDetailLevel.Basic);
        TaskTreeBuilder.OrderAndBuildTree(rows, byUid.ContainsKey(0));
        var tasks = rows.Where(HasNameAndStart).Select(r => r.Task).ToList();
        return (tasks, ToGanttLinks(relations));
    }

    public List<MspdiTask> ReadMspdi() => ReadAllDetailed().tasks;

    internal (List<MspdiTask> tasks, List<GanttLink> links) ReadDetailed(bool includeAll = false) =>
        includeAll ? ReadAllDetailed() : ReadFilteredDetailed();

    private (List<MspdiTask> tasks, List<GanttLink> links) ReadAllDetailed()
    {
        var (rows, byUid, relations) = ReadBaseSchedule(TaskDetailLevel.Detailed);
        var calendars = new MppCalendars(getStream, projectProps, version);
        SlackCalculator.EnrichMspdiMetrics(rows, SourceAssignmentTaskIds(), calendars, values);
        TaskTreeBuilder.OrderAndBuildTree(rows, byUid.ContainsKey(0));
        SlackCalculator.ComputeFreeSlack(rows, byUid, relations, calendars, values);
        ConstraintReader.AttachPredecessors(byUid, relations);
        return (rows.Select(r => r.Mspdi!).ToList(), ToGanttLinks(relations));
    }

    private (List<MspdiTask> tasks, List<GanttLink> links) ReadFilteredDetailed()
    {
        var (rows, byUid, relations) = ReadBaseSchedule(TaskDetailLevel.Detailed);
        TaskTreeBuilder.OrderAndBuildTree(rows, byUid.ContainsKey(0));
        ConstraintReader.AttachPredecessors(byUid, relations);
        var tasks = rows.Where(HasNameAndStart).Select(r => r.Mspdi!).ToList();
        return (tasks, ToGanttLinks(relations));
    }

    private static bool HasNameAndStart(TaskRow row) => row.HasName && row.Task.StartDate != null;

    private static List<GanttLink> ToGanttLinks(List<RelationRow> relations) =>
        relations.Select(r => r.Link).ToList();

    private (List<TaskRow> Rows, Dictionary<int, TaskRow> ByUid, List<RelationRow> Relations) ReadBaseSchedule(TaskDetailLevel detailLevel)
    {
        var rows = ReadTaskRows(detailLevel);
        var byUid = new Dictionary<int, TaskRow>(rows.Count);
        foreach (var row in rows)
        {
            if (!byUid.TryAdd(row.Task.UniqueID, row))
                throw new InvalidDataException($"Duplicate task unique ID: {row.Task.UniqueID}.");
        }
        var relations = ConstraintReader.ReadLinks(getStream, byUid, values, version);
        return (rows, byUid, relations);
    }

    private List<TaskRow> ReadTaskRows(TaskDetailLevel detailLevel)
    {
        bool includeDetails = detailLevel == TaskDetailLevel.Detailed;
        var rows = new List<TaskRow>();
        var byId = new Dictionary<int, TaskRow>();
        foreach (var (uid, index) in SelectRecords())
        {
            if (index is not int i) continue;
            var row = decoder.Decode(uid, i, includeDetails);
            int id = row.Task.SortOrder!.Value;
            if (byId.TryGetValue(id, out var old))
            {
                if (row.IsNull && old.IsNull || !row.IsNull && !vars.Has(uid)) continue;
                if (!row.IsNull && !old.HasName) rows.Remove(old);
            }
            rows.Add(row);
            byId[id] = row;
        }
        return rows;
    }

    // ResourceAssignmentFactory.process accepts active FixedMeta rows whose UID exists in VarMeta.
    private HashSet<int> SourceAssignmentTaskIds()
    {
        if (StreamTables.TryLoad(getStream, MppStreams.AssignmentDir, MppTableLayout.AssignmentFixedMetaStride) is not { } tables) return [];
        var descriptors = projectProps[ProjectProp.AssignmentDescriptors] ?? projectProps[ProjectProp.AssignmentDescriptorsAlt];
        int uidOffset = 0, taskOffset = 4;
        if (descriptors != null)
        {
            uidOffset = taskOffset = -1;
            FieldMap.ParseDescriptors(descriptors, "Truncated assignment field map.", (id, block, offset) =>
            {
                if (offset == MppSignatures.UnsetFieldOffset || block != 0 || (id & MppSignatures.FieldPrefixMask) != MppSignatures.AssignmentFieldPrefix) return;
                if ((id & MppSignatures.FieldKeyMask) == 0) uidOffset = offset;
                if ((id & MppSignatures.FieldKeyMask) == 1) taskOffset = offset;
            });
            if (uidOffset < 0 || taskOffset < 0) throw new InvalidDataException("Assignment UID mapping missing.");
        }
        var (table, variables) = tables;
        var result = new HashSet<int>();
        for (int i = 0; i < table.Count; i++)
        {
            var m = table.Meta(i);
            if (m.IsEmpty || m[0] != 0) continue;
            var record = table.Record(i);
            if (record.Length < Math.Max(uidOffset, taskOffset) + 4) continue;
            int uid = I32(record, uidOffset);
            if (variables.Has(uid)) result.Add(I32(record, taskOffset));
        }
        return result;
    }
}
