using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static ProjectSchedule.Mpp.Bytes;

namespace ProjectSchedule.Mpp;

public static partial class ProjectFileProcessor
{
    /// <remarks>
    /// Parity-locked with the original ProjectLogsAPI: links are built from the full task model, so a link's
    /// Source or Target may refer to a task that was filtered out of <c>tasks</c> (no name or no start date).
    /// </remarks>
    public static (List<GanttTask> tasks, List<GanttLink> links) GetTasks(string filePath)
    {
        ValidateMppExtension(filePath);
        return OpenReader(filePath).ReadGantt();
    }

    public static IReadOnlyList<MspdiTask> ReadMspdiTasks(string filePath) =>
        OpenReader(filePath).ReadMspdi();

    private static void ValidateMppExtension(string filePath)
    {
        string? ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext)) throw new ArgumentException("Filename has no extension");
        if (!ext.Equals(".mpp", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Unsupported file extension: " + ext[1..].ToUpper(CultureInfo.CurrentCulture));
    }

    private static MppReader OpenReader(string filePath)
    {
        var file = new CompoundFile(filePath);
        return new MppReader(file.Optional, ReadVersion(file));
    }

    internal static int ReadVersion(CompoundFile file)
    {
        byte[] compObj = file.Read(MppStreams.CompObj);
        int pos = 28;
        string application = NextString();
        if (NextString() != "MSProject.MPP14") throw new NotSupportedException("Expected an MPP14 project.");
        var rootProps = new Props(file.Optional(MppStreams.RootProps14));
        if (rootProps[ProjectProp.ProtectedStreamFlag] is { Length: > 0 } flags && flags[0] != 0)
            throw new NotSupportedException("Protected MPP14 streams are outside this reader's supported inputs.");
        var match = ProjectVersionRegex().Match(application);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

        string NextString()
        {
            if (pos > compObj.Length - 4) throw new InvalidDataException("Truncated CompObj.");
            int size = I32(compObj, pos);
            pos += 4;
            if (size < 1 || size > compObj.Length - pos) throw new InvalidDataException("Invalid CompObj string.");
            string value = Encoding.Latin1.GetString(compObj, pos, size - 1);
            pos += size;
            return value;
        }
    }

    [GeneratedRegex(@"^Microsoft\.Project[ .](\d+)\.0$", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectVersionRegex();
}
