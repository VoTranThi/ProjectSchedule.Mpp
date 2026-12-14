using System.Globalization;

namespace ProjectSchedule.Mpp;

internal static class TaskTreeBuilder
{
    public static void OrderAndBuildTree(List<TaskRow> rows, bool hasRootZero)
    {
        AssignSortOrder(rows, hasRootZero);
        if (rows.Count > 1)
            BuildOutlineHierarchy(rows);
    }

    private static void AssignSortOrder(List<TaskRow> rows, bool hasRootZero)
    {
        var regular = new SortedDictionary<long, TaskRow>();
        var missing = new SortedDictionary<int, TaskRow>();
        foreach (var r in rows)
            if (r.Order is long key) regular[key] = r; else missing[r.Task.SortOrder!.Value] = r;

        int firstId = hasRootZero ? 0 : 1;
        var ordered = OrderRows(regular, missing, firstId);
        AssignSequentialSortOrder(ordered, firstId);

        var sorted = rows.OrderBy(r => r.Task.SortOrder).ToList();
        rows.Clear();
        rows.AddRange(sorted);
    }

    private static SortedDictionary<int, TaskRow> OrderRows(
        SortedDictionary<long, TaskRow> regular,
        SortedDictionary<int, TaskRow> missing,
        int firstId)
    {
        int step = (missing.Count / 1000 + 1) * 2000;
        int pos = firstId * step;
        var ordered = new SortedDictionary<int, TaskRow>();
        foreach (var r in regular.Values) { ordered[pos] = r; pos += step; }

        int inserted = 0;
        var shifts = new Dictionary<int, int>();
        foreach (var (id, r) in missing)
        {
            int anchor = (id - inserted++) * step, slot = anchor;
            int shift = shifts.TryGetValue(anchor, out int used) ? used + 1 : 0;
            while (ordered.ContainsKey(slot))
            {
                if (++shift == step) throw new InvalidDataException("Unable to fix task order.");
                slot = anchor - step + shift;
            }
            shifts[anchor] = shift;
            ordered[slot] = r;
        }
        return ordered;
    }

    private static void AssignSequentialSortOrder(SortedDictionary<int, TaskRow> ordered, int firstId)
    {
        foreach (var r in ordered.Values) r.Task.SortOrder = firstId++;
    }

    private static void BuildOutlineHierarchy(List<TaskRow> rows)
    {
        var parents = new Stack<TaskRow>();
        int roots = 0;
        foreach (var r in rows)
        {
            if (r.IsNull) { roots++; continue; }
            while (parents.Count > 0 && parents.Peek().OutlineLevel >= r.OutlineLevel) parents.Pop();
            parents.TryPeek(out var parent);
            r.Task.Parent = parent?.Task.UniqueID;
            int number = parent == null ? ++roots : ++parent.Children;
            string code = number.ToString(CultureInfo.InvariantCulture);
            string ChildCode(string? prefix) => prefix is null or "0" ? code : prefix + "." + code;
            if (r.Mspdi != null)
                r.Mspdi.Metadata.OutlineNumber = parent == null && r.Task.UniqueID == 0 ? "0" : ChildCode(parent?.Mspdi?.Metadata.OutlineNumber);
            r.Task.WBS ??= parent == null && r.Task.UniqueID == 0 ? "0" : ChildCode(parent?.Task.WBS);
            if (parent?.Mspdi != null) parent.Mspdi.Flags.Summary = true;
            parents.Push(r);
        }
    }
}
