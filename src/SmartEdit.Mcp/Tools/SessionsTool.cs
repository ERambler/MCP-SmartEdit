using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

/// <summary>#38 (v0.13.6): sessions ВНОВЬ ВИДИМ — управление сессиями (кто что держит, чьи правки висят) по полевым данным нужна агенту так же, как close.</summary>
sealed class SessionsTool : ToolBase {
    public override string Name => "sessions";
    public override string Description =>
        "Who holds which document: open documents, unsaved edits, attached editors. Pair with close(path).";
    public override string InputSchemaJson => """{"type":"object","properties":{},"required":[]}""";

    public override Task<string> ExecuteAsync(JsonElement args, CancellationToken ct)
        => Task.FromResult(Json(new SessionsResult {
            Sessions = [.. Sessions.Map.Values.OrderBy(a => a.Doc.Path).ThenBy(a => a.Id).Select(a => new SessionDto {
                SessionId = a.Id, Path = a.Doc.Path, Rev = a.Doc.Rev, Dirty = a.Doc.Dirty,
                TotalLines = a.Doc.TotalLines, Bytes = a.Doc.Bytes,
                Note = a.Note, PendingEdits = a.Doc.PendingEdits.GetValueOrDefault(a.Id), Stale = a.Stale,
            })],
        }, RpcJson.Wire.SessionsResult));
}

public sealed class SessionsResult {
    public SessionDto[] Sessions { get; init; } = [];
}

public sealed class SessionDto {
    public string SessionId { get; init; } = "";
    public string Path { get; init; } = "";
    public int Rev { get; init; }
    public bool Dirty { get; init; }
    public int TotalLines { get; init; }
    public long Bytes { get; init; }
    public string? Note { get; init; }        // v0.4
    public int PendingEdits { get; init; }    // несохранённые правки этого подключения
    public bool Stale { get; init; }
}
