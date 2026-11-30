namespace AgentLib.Tools;

internal static class ToolPathDisplayFormatter
{
    internal static string? Format(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string normalizedPath = path.Trim().Replace('/', '\\').TrimEnd('\\');
        string[] segments = normalizedPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length switch
        {
            0 => normalizedPath,
            1 => segments[0],
            _ => $"{segments[^2]}\\{segments[^1]}",
        };
    }
}
