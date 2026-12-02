using System.Text;
using System.Text.RegularExpressions;

namespace WorkshopUpload;

/// <summary>Builds the Workshop change note from the newest section of a semantic-release CHANGELOG.md.</summary>
internal static partial class ChangeNote
{
    private const int MaxLength = 1000;

    /// <summary>
    /// Reads the first level-1 section of <paramref name="changelogPath"/>, refuses when its version differs from
    /// <paramref name="version"/> or its package name from <paramref name="package"/>, and returns the note: the
    /// heading, each <c>###</c> sub-heading, and each entry's text, its wrapped lines joined, without links or commit
    /// and issue references.
    /// </summary>
    public static string Build(string changelogPath, string package, string version)
    {
        if (!File.Exists(changelogPath))
        {
            throw new RefusalException($"{changelogPath} is missing");
        }

        var lines = File.ReadAllLines(changelogPath);
        var start = Array.FindIndex(lines, l => l.StartsWith("# ", StringComparison.Ordinal));
        if (start < 0)
        {
            throw new RefusalException($"{changelogPath} has no version section");
        }

        var heading = HeadingPattern().Match(lines[start]);
        if (!heading.Success)
        {
            throw new RefusalException($"the newest {changelogPath} heading is not a release heading: {lines[start]}");
        }

        var name = heading.Groups["name"].Value;
        var headingVersion = heading.Groups["version"].Value;
        if (name != package || headingVersion != version)
        {
            throw new RefusalException(
                $"the newest CHANGELOG.md section is {name}-v{headingVersion}, but the package is {package}-v{version}");
        }

        var note = new StringBuilder();
        note.Append(name).Append("-v").Append(headingVersion).Append(" (").Append(heading.Groups["date"].Value).Append(')');

        var inEntry = false;
        for (var i = start + 1; i < lines.Length && !lines[i].StartsWith("# ", StringComparison.Ordinal); i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#'))
            {
                inEntry = false;
                if (line.StartsWith("### ", StringComparison.Ordinal))
                {
                    note.Append("\n\n").Append(line[4..].Trim());
                }
            }
            else if (line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal))
            {
                inEntry = true;
                note.Append("\n- ").Append(CleanEntry(line[2..]));
            }
            else if (inEntry && CleanEntry(line) is { Length: > 0 } continuation)
            {
                // A wrapped entry continues on the following lines.
                note.Append(' ').Append(continuation);
            }
        }

        var text = note.ToString();
        if (text.Length > MaxLength)
        {
            throw new RefusalException($"the change note is {text.Length} characters, more than the {MaxLength} allowed");
        }

        return text;
    }

    private static string CleanEntry(string entry)
    {
        var text = ScopePrefixPattern().Replace(entry, string.Empty);
        text = ClosesPattern().Replace(text, string.Empty);
        text = ReferenceGroupPattern().Replace(text, string.Empty);
        return text.Trim();
    }

    // "# [naturallighting-v1.4.1](https://…) (2026-12-02)" or "# naturallighting-v1.4.1 (2026-12-02)"
    [GeneratedRegex(@"^# (?:\[(?<name>[^\]]+?)-v(?<version>[^\]\s]+)\]\([^)]*\)|(?<name>\S+?)-v(?<version>\S+))\s+\((?<date>[^)]+)\)\s*$")]
    private static partial Regex HeadingPattern();

    // "**naturallighting:** "
    [GeneratedRegex(@"^\*\*[^*]+:\*\*\s*")]
    private static partial Regex ScopePrefixPattern();

    // ", closes [#24](https://…) [#22](https://…)"
    [GeneratedRegex(@",\s*closes\s.*$")]
    private static partial Regex ClosesPattern();

    // " ([78164b5](https://…))" or " ([#25](https://…))"
    [GeneratedRegex(@"\s*\(\[[^\]]*\]\([^)]*\)\)")]
    private static partial Regex ReferenceGroupPattern();
}
