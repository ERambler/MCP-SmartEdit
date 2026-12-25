using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

/// <summary>#38 (v0.13.6): close ВНОВЬ ВИДИМ — полевые данные показали: агент, упёршийся в бюджет сессий, не видит инструментов управления (скрытые тула агент не знает). Ритуалом так и не является: чистые сессии авто-освобождаются (v0.8.2) и авто-вытесняются (#24); close = управление бюджетом/подключениями + осознанный сброс своих правок.</summary>
sealed class CloseTool : ToolBase {
    public override string Name => "close";
    public override string Description =>
        "Detach from a document by path or session_id. Unsaved edits refuse unless discard=true (a shadow copy stays). Clean sessions free themselves: no need to close routinely.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "discard":{"type":"boolean","description":"drop my unsaved edits; a .smartedit-shadow copy stays"}
        },"required":[]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        // v0.9: close по пути тоже (Resolve): гасит path-attachment этого документа
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        string id = att.Id;
        bool discard = args.GetBool("discard");
        var doc = att.Doc;
        // detach: не последний — просто отключение (документ жив у peers); последний — гашение документа
        var (wasDirty, disposed, shadow) = await LockedAsync(doc, () => Sessions.Detach(id, discard));
        if (disposed) doc.Dispose(); // семафор гасим уже после Release
        return Json(new CloseResult {
            Closed = true, Dirty = wasDirty,
            // dirty+discard последним закрывающим оставил shadow — несохранённое можно вернуть копированием поверх
            Shadow = shadow,
        }, RpcJson.Wire.CloseResult);
    }
}

public sealed class CloseResult {
    public bool Closed { get; init; }
    public bool Dirty { get; init; }
    public string? Shadow { get; init; } // путь к shadow, если discard грязной сессии оставил страховку на диске
}
