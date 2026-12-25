using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

sealed class CheckTool : ByNameTool {
    public override string Name => "check";
    public override string Description =>
        "Bracket balance audit of a line range (default: whole file); strings and comments are skipped. Changes nothing.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "start":{"type":"integer"},
          "end":{"type":"integer"}
        },"required":[]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var s = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path")).Doc;
        int start = args.GetInt("start", 0);
        int end = args.GetInt("end", 0);
        var problems = await LockedAsync(s, () => s.CheckBrackets(start, end));
        return Json(new CheckResult { Problems = problems.ToArray() }, RpcJson.Wire.CheckResult);
    }
}

public sealed class CheckResult {
    public string[] Problems { get; init; } = [];
}
