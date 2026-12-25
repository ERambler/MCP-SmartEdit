using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

sealed class ReplaceLinesTool : ToolBase {
    public override string Name => "replace_lines";
    public override string Description =>
        "Replace lines start..end (1-based, inclusive) with new_text ('' = delete). expect_old = the exact current text of the range: it catches stale line numbers. Several edits: edit_batch.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "start":{"type":"integer"},
          "end":{"type":"integer"},
          "new_text":{"type":"string"},
          "expect_old":{"type":"string","description":"exact current text of start..end"},
          "expected_rev":{"type":"integer"},
          "retry_on_stale":{"type":"boolean","description":"retry once on a stale rev when provably safe"},
          "dry_run":{"type":"boolean"}
        },"required":["start","end","new_text"]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        int start = args.GetRequiredInt("start");
        int end = args.GetRequiredInt("end");
        string newText = args.GetString("new_text");
        int expectedRev = args.GetInt("expected_rev", att.LastSeenRev); // v0.9: omit = последний увиденный rev
        bool dryRun = args.GetBool("dry_run");
        string? expectOld = args.GetNullableString("expect_old");
        bool retryOnStale = args.GetBool("retry_on_stale", true); // v0.8: recovery по умолчанию (opt-out: false)
        // retry живёт ВНУТРИ блокировки: между проверкой и повторным применением rev не двинется
        var outcome = await LockedAsync(s, () => {
            try { return s.ReplaceLines(start, end, newText, expectedRev, dryRun, expectOld, att.Id); }
            catch (ToolException tex) when (tex.Kind == ToolException.StaleRev && retryOnStale) {
                return StaleRecovery.RecoverReplace(s, att.Id, start, end, newText, expectedRev, dryRun, expectOld);
            }
        });
        att.LastSeenRev = outcome.Rev; // v0.9: ответ доставил состояние
        return Json(new MutationResult {
            Rev = outcome.Rev, TotalLines = outcome.TotalLines, Diff = outcome.Diff, DryRun = outcome.DryRun,
            Brackets = outcome.Brackets?.ToArray(),
            Recovered = outcome.Recovered, Intervening = outcome.Intervening?.ToArray(),
            Diagnostics = outcome.Diags?.Select(d => new DiagDto { Line = d.Line, Code = d.Code, Message = d.Message }).ToArray(),
            Unsaved = s.Dirty, // v0.9.3: применено в RAM, НЕ сохранено — не забудь save(path)
            Blind = outcome.Blind, // #5: правка вслепую (только при open(attention:true))
        }, RpcJson.Wire.MutationResult);
    }
}
