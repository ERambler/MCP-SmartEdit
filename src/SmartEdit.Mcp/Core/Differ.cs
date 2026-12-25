using System.Text;

namespace SmartEdit.Mcp.Core;

/// <summary>
/// Minimal unified diff: we know the replaced range, no LCS needed.
/// v0.13.7: added lines are no longer echoed in full: the agent has just written them, and a 150-line insert
/// answered with tens of thousands of tokens. Removed lines stay complete: those the agent cannot reconstruct.
/// </summary>
public static class Differ {
    /// <summary>Up to this many added lines the diff is a complete confirmation.</summary>
    const int FullEcho = 12;
    /// <summary>Beyond FullEcho only the first and the last rows are shown, with a counter in between.</summary>
    const int Edge = 5;
    /// <summary>A longer diff row is cut: one line can always be read back with show.</summary>
    const int RowCap = 240;

    public static string Unified(
        IReadOnlyList<string> before, IReadOnlyList<string> oldLines, IReadOnlyList<string> newLines,
        IReadOnlyList<string> after, int startLine, int cap = 200) {
        var sb = new StringBuilder();
        int anchor = Math.Max(1, startLine - before.Count);
        int oldSpan = before.Count + oldLines.Count + after.Count;
        int newSpan = before.Count + newLines.Count + after.Count;
        sb.Append($"@@ -{anchor},{oldSpan} +{anchor},{newSpan} @@\n");
        var rows = before.Select(l => (" ", l))
            .Concat(oldLines.Select(l => ("-", l)))
            .Concat(Added(newLines))
            .Concat(after.Select(l => (" ", l)));
        int shown = 0;
        foreach (var (prefix, row) in rows) {
            if (shown++ == cap) {
                sb.Append($"… [diff truncated at {cap} lines]\n");
                break;
            }
            sb.Append(prefix).Append(row.Length <= RowCap ? row : row[..RowCap] + "…").Append('\n');
        }
        return sb.ToString();
    }

    static IEnumerable<(string Prefix, string Row)> Added(IReadOnlyList<string> lines) {
        if (lines.Count <= FullEcho) {
            foreach (var l in lines) yield return ("+", l);
            yield break;
        }
        for (int i = 0; i < Edge; i++) yield return ("+", lines[i]);
        yield return (" ", $"… [+{lines.Count - 2 * Edge} lines omitted: you just wrote them; show(path) to verify]");
        for (int i = lines.Count - Edge; i < lines.Count; i++) yield return ("+", lines[i]);
    }
}
