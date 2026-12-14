using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

internal static class ConstraintReader
{
    public static List<RelationRow> ReadLinks(
        Func<string, byte[]?> getStream,
        Dictionary<int, TaskRow> tasks,
        Values values,
        int version)
    {
        var result = new List<RelationRow>();
        var meta = getStream(MppStreams.ConstraintDir + "FixedMeta");
        if (meta == null) return result;
        var dataStream = getStream(MppStreams.ConstraintDir + "FixedData")
            ?? throw new InvalidDataException("Missing OLE stream: " + MppStreams.ConstraintDir + "FixedData");
        var table = new FixedTable(meta, dataStream, MppTableLayout.DefaultFixedMetaStride);
        var firstSeen = new Dictionary<(int, int), (int Type, double Lag, int Unit)>();

        for (int i = 0; i < Math.Min(table.Count, table.Declared); i++)
        {
            var linkData = ReadLink(table, i, tasks, values, version);
            if (linkData == null || IsDuplicate(linkData.Value, firstSeen)) continue;
            var link = new GanttLink
            {
                Id = linkData.Value.Id,
                Source = linkData.Value.From,
                Target = linkData.Value.To,
                LinkType = linkData.Value.Type switch
                {
                    MppRelationType.FinishFinish => "FinishFinish",
                    MppRelationType.StartFinish => "StartFinish",
                    MppRelationType.StartStart => "StartStart",
                    _ => "FinishStart"
                }
            };
            result.Add(new RelationRow(link, linkData.Value.From, linkData.Value.To, linkData.Value.Type, linkData.Value.Value, linkData.Value.Unit));
        }
        return result;
    }

    private static LinkData? ReadLink(
        FixedTable table,
        int index,
        Dictionary<int, TaskRow> tasks,
        Values values,
        int version)
    {
        if (U16(table.Meta(index), 0) != 0) return null;
        var data = table.Record(index, exact: 20);
        if (data.Length < 20) return null;
        int from = I32(data, 4), to = I32(data, 8);
        if (from == 0 || to == 0 || from == to || !tasks.ContainsKey(from) || !tasks.ContainsKey(to)) return null;

        int type = U16(data, 12);
        if (type > MppRelationType.StartStart) type = MppRelationType.FinishStart;
        int lag = I32(data, version > 14 ? 14 : 16);
        int unitCode = U16(data, version > 14 ? 18 : 14) & MppTimeUnit.UnitMask;
        int unit = unitCode == MppTimeUnit.ProjectDefault ? MppTimeUnit.Days : values.Unit(unitCode);
        double value = values.Duration(lag, unit) ?? 0;
        return new LinkData(I32(data, 0), from, to, type, value, unit);
    }

    private static bool IsDuplicate(
        LinkData link,
        Dictionary<(int, int), (int Type, double Lag, int Unit)> firstSeen)
    {
        var key = (link.From, link.To);
        if (firstSeen.TryGetValue(key, out var old) && old.Type == link.Type)
        {
            //  Duration.compareTo uses an 8-hour day for cross-unit comparisons.
            double converted = link.Unit == old.Unit
                ? link.Value
                : link.Value * DurationUnits.StandardMinutes(link.Unit) / DurationUnits.StandardMinutes(old.Unit);
            if (Math.Abs(old.Lag - converted) < 1e-5) return true;
        }
        firstSeen.TryAdd(key, (link.Type, link.Value, link.Unit));
        return false;
    }

    private readonly record struct LinkData(int Id, int From, int To, int Type, double Value, int Unit);

    public static void AttachPredecessors(Dictionary<int, TaskRow> byUid, List<RelationRow> relations)
    {
        foreach (var relation in relations)
        {
            var source = byUid[relation.SourceUid].Mspdi!;
            var target = byUid[relation.TargetUid].Mspdi!;
            bool external = source.Metadata.SubprojectTaskId.GetValueOrDefault() != 0;
            string? crossName = external ? source.Metadata.SubprojectFile + "\\" + source.Metadata.SubprojectTaskId : null;
            target.AddPredecessor(new MspdiPredecessor(relation.SourceUid, relation.Type, relation.Lag, relation.Unit, external, crossName));
        }
    }
}
