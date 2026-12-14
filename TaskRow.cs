namespace ProjectSchedule.Mpp;

/// <summary>
/// A decoded task record. When <see cref="Mspdi"/> is present it is the single source of truth for
/// <see cref="HasName"/>, <see cref="IsNull"/> and <see cref="OutlineLevel"/>; otherwise they are plain local fields.
/// </summary>
internal sealed class TaskRow(MspdiTask? mspdi = null)
{
    private bool hasName, isNull;
    private int outlineLevel;

    public MspdiTask? Mspdi { get; } = mspdi;
    public GanttTask Task { get; } = mspdi?.Task ?? new GanttTask();

    public bool HasName
    {
        get => Mspdi?.Flags.HasName ?? hasName;
        set { if (Mspdi != null) Mspdi.Flags.HasName = value; else hasName = value; }
    }

    public bool IsNull
    {
        get => Mspdi?.Flags.IsNull ?? isNull;
        set { if (Mspdi != null) Mspdi.Flags.IsNull = value; else isNull = value; }
    }

    public int OutlineLevel
    {
        get => Mspdi?.Metadata.OutlineLevel ?? outlineLevel;
        set { if (Mspdi != null) Mspdi.Metadata.OutlineLevel = value; else outlineLevel = value; }
    }

    public long? Order;
    public int Children;
}

internal readonly record struct RelationRow(GanttLink Link, int SourceUid, int TargetUid, int Type, double Lag, int Unit);
