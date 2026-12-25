using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

// v0.3: атомарная серия правок одним вызовом.

sealed class BatchTool : ToolBase {
    public override string Name => "edit_batch";
    public override string Description =>
        "Several line edits in ONE call, all or nothing: edits=[{start,end,new_text,expect_old?}] on the current numbering (applied bottom-up). end=start-1 inserts before start. One bad edit rejects the batch.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "edits":{"type":"array","maxItems":200,"items":{"type":"object","properties":{"start":{"type":"integer"},"end":{"type":"integer","description":"start-1 = insert before start"},"new_text":{"type":"string"},"expect_old":{"type":"string","description":"exact current text of the range"}},"required":["start","end","new_text"]}},
          "expected_rev":{"type":"integer"},
          "retry_on_stale":{"type":"boolean","description":"default true"},
          "dry_run":{"type":"boolean"}
        },"required":["edits"]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        int expectedRev = args.GetInt("expected_rev", att.LastSeenRev); // v0.9: omit = последний увиденный rev
        bool dryRun = args.GetBool("dry_run");
        bool retryOnStale = args.GetBool("retry_on_stale", true); // v0.8: recovery по умолчанию (opt-out: false)
        var ops = new List<BatchOp>();
        if (args.ValueKind == JsonValueKind.Object
            && args.TryGetProperty("edits", out var arr) && arr.ValueKind == JsonValueKind.Array) {
            foreach (var e in arr.EnumerateArray()) {
                if (e.ValueKind != JsonValueKind.Object)
                    throw new ToolException(ToolException.InvalidArgs, "each edit must be an object {start,end,new_text,expect_old?}");
                ops.Add(new BatchOp(e.GetRequiredInt("start"), e.GetRequiredInt("end"),
                    e.GetString("new_text"), e.GetNullableString("expect_old")));
            }
        }
        var outcome = await LockedAsync(s, () => {
            try { return s.EditBatch(ops, expectedRev, dryRun, att.Id); }
            catch (ToolException tex) when (tex.Kind == ToolException.StaleRev && retryOnStale) {
                return StaleRecovery.RecoverBatch(s, att.Id, ops, expectedRev, dryRun);
            }
        });
        att.LastSeenRev = outcome.Rev; // v0.9: ответ доставил состояние
        return Json(new BatchResult {
            Rev = outcome.Rev, TotalLines = outcome.TotalLines, Applied = outcome.Applied, DryRun = outcome.DryRun,
            Diffs = outcome.Diffs.ToArray(), Brackets = outcome.Brackets?.ToArray(),
            Recovered = outcome.Recovered, Intervening = outcome.Intervening?.ToArray(),
            Diagnostics = outcome.Diags?.Select(d => new DiagDto { Line = d.Line, Code = d.Code, Message = d.Message }).ToArray(),
            Unsaved = s.Dirty, // v0.9.3: применено в RAM, НЕ сохранено — save(path)
            Blind = outcome.Blind, // #5
        }, RpcJson.Wire.BatchResult);
    }
}
