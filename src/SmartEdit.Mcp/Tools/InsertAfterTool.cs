using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

sealed class InsertAfterTool : ToolBase {
    public override string Name => "insert_after";
    public override string Description =>
        "Insert text after line N (N=0: at the top).";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "line":{"type":"integer","description":"0 = top of file"},
          "text":{"type":"string"},
          "expected_rev":{"type":"integer"},
          "dry_run":{"type":"boolean"}
        },"required":["line","text"]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        int line = args.GetRequiredInt("line");
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String)
            throw new ToolException(ToolException.InvalidArgs,
                "missing required argument 'text' (insert_after takes: path|session_id, line, text, expected_rev?, dry_run?)");
        string text = t.GetString()!;
        int expectedRev = args.GetInt("expected_rev", att.LastSeenRev); // v0.9: omit = последний увиденный rev
        bool dryRun = args.GetBool("dry_run");
        var outcome = await LockedAsync(s, () => s.InsertAfter(line, text, expectedRev, dryRun, att.Id));
        att.LastSeenRev = outcome.Rev; // v0.9: ответ доставил состояние
        return Json(new MutationResult {
            Rev = outcome.Rev, TotalLines = outcome.TotalLines, Diff = outcome.Diff, DryRun = outcome.DryRun,
            Brackets = outcome.Brackets?.ToArray(),
            Unsaved = s.Dirty, // v0.9.3: применено в RAM, НЕ сохранено — не забудь save(path)
            Blind = outcome.Blind, // #5
        }, RpcJson.Wire.MutationResult);
    }
}
