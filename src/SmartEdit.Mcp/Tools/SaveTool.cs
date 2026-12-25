using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

sealed class SaveTool : ToolBase {
    public override string Name => "save";
    public override string Description =>
        "Write the edits to disk. The syntax gate refuses NEW errors (syntax_gate): fix them, or force=true to publish anyway; force also overwrites a file that changed on disk since open. rev does not change.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "backup":{"type":"boolean","description":"default true: leaves a .smartedit-bak file"},
          "encoding":{"type":"string","enum":["keep","utf8"],"description":"default keep: original encoding and BOM"},
          "force":{"type":"boolean","description":"publish despite syntax errors or external disk changes"}
        },"required":[]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        bool backup = args.GetBool("backup", true);
        string encoding = args.GetString("encoding", "keep");
        bool force = args.GetBool("force");
        var outcome = await LockedAsync(s, () => s.Save(backup, encoding, force, att.Id));
        return Json(new SaveResult {
            BytesWritten = outcome.BytesWritten, BackupPath = outcome.BackupPath, Hash = outcome.Hash, Encoding = outcome.Encoding,
            Gate = outcome.GateStatus,
            GateErrors = (outcome.GateNew ?? []).Select(d => new GateErrorDto {
                Kind = d.Kind, Token = d.Token, Row = d.Row, Col = d.Col, Fragment = d.Fragment,
            }).ToArray(),
        }, RpcJson.Wire.SaveResult);
    }
}

public sealed class SaveResult {
    public long BytesWritten { get; init; }
    public string? BackupPath { get; init; }
    public string Hash { get; init; } = "";
    public string Encoding { get; init; } = "";
    /// <summary>gate/v1: off|pass|forced|degraded|skipped_too_large|off_disabled|off_no_grammar. forced = сохранено с новыми ошибками через force.</summary>
    public string Gate { get; init; } = "off";
    public GateErrorDto[] GateErrors { get; init; } = []; // новые синтаксические ошибки (инфо при pass, список при forced)
}
