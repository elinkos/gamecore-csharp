using System.Linq;

namespace Game.Foundation.Hosting.Persistence;

internal static class PersistencePath
{
    public static string NormalizeRelativePath(string logicalPath, string paramName = "logicalPath")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logicalPath, paramName);

        var trimmed = logicalPath.Trim();
        var normalized = trimmed.Replace('\\', '/');
        var isDriveRelative = normalized.Length >= 2 && char.IsLetter(normalized[0]) && normalized[1] == ':';
        if (Path.IsPathRooted(trimmed) ||
            Path.IsPathRooted(normalized) ||
            normalized.StartsWith('/') ||
            isDriveRelative)
        {
            throw new ArgumentException(
                $"Logical path '{logicalPath}' must be relative and must not escape the user directory.",
                paramName);
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(static segment => segment == ".."))
        {
            throw new ArgumentException(
                $"Logical path '{logicalPath}' must be relative and must not escape the user directory.",
                paramName);
        }

        var canonical = new List<string>(segments.Length);
        foreach (var segment in segments)
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment.Contains(':')
                || segment.EndsWith('.')
                || segment.EndsWith(' ')
                || HasInvalidFileNameChar(segment)
                || IsWindowsReservedDeviceName(segment))
            {
                throw new ArgumentException(
                    $"Logical path '{logicalPath}' contains an invalid or reserved segment '{segment}'.",
                    paramName);
            }

            canonical.Add(segment);
        }

        if (canonical.Count == 0)
        {
            throw new ArgumentException(
                $"Logical path '{logicalPath}' must point to a file inside the user directory.",
                paramName);
        }

        return string.Join('/', canonical);
    }

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private static bool HasInvalidFileNameChar(string segment)
    {
        foreach (var ch in segment)
        {
            if (ch < 32 || ch is '<' or '>' or '"' or '|' or '?' or '*')
            {
                return true;
            }
        }

        return segment.IndexOfAny(InvalidFileNameChars) >= 0;
    }

    private static bool IsWindowsReservedDeviceName(string segment)
    {
        var dot = segment.IndexOf('.');
        var stem = (dot >= 0 ? segment[..dot] : segment).TrimEnd(' ', '.');
        if (stem.Length is < 3 or > 4)
        {
            return false;
        }

        return stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)
            || (stem.Length == 4
                && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                    || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                && stem[3] is >= '1' and <= '9');
    }
}
