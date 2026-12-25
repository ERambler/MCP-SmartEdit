using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

/// <summary>Undo: отменяет последние n правок; сам является новой правкой — undo(undo) = redo.</summary>
sealed class UndoTool : ToolBase {
    public override string Name => "undo";
    public override string Description =>
        "Undo the last n edits as a new rev (undo after undo = redo). undo_conflict if the original text is gone or no longer unique.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "n":{"type":"integer","description":"default 1, max 20"},
          "expected_rev":{"type":"integer"},
          "dry_run":{"type":"boolean"}
        },"required":[]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        int n = Math.Clamp(args.GetInt("n", 1), 1, 20);
        int expectedRev = args.GetInt("expected_rev", att.LastSeenRev); // v0.9: omit = последний увиденный rev
        bool dryRun = args.GetBool("dry_run");
        var outcome = await LockedAsync(s, () => s.Undo(n, expectedRev, dryRun, att.Id));
        att.LastSeenRev = outcome.Rev; // v0.9: ответ доставил состояние
        return Json(new BatchResult {
            Rev = outcome.Rev, TotalLines = outcome.TotalLines, Applied = outcome.Applied, DryRun = outcome.DryRun,
            Diffs = outcome.Diffs.ToArray(), Brackets = outcome.Brackets?.ToArray(),
            Unsaved = s.Dirty, // v0.9.3
        }, RpcJson.Wire.BatchResult);
    }
}
