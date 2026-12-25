using System.Collections.Concurrent;
using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

public interface ITool {
    string Name { get; }
    string Description { get; }
    /// <summary>JSON Schema входных аргументов (объект).</summary>
    string InputSchemaJson { get; }
    /// <summary>
    /// #22 (v0.12.2): скрыт из tools/list (нулевая телеметрия), но вызов ПО ИМЕНИ живёт —
    /// ответ несёт deprecation-предупреждение, журнал пишет deprecated:name.
    /// </summary>
    bool Hidden => false;
    /// <summary>
    /// v0.13.8: not in tools/list (the manifest is paid on every turn), but a supported tool: named in the
    /// initialize instructions and in help(), answers by name with no wrapper.
    /// </summary>
    bool Unlisted => false;
    Task<string> ExecuteAsync(JsonElement args, CancellationToken ct);
}

/// <summary>Базовый класс скрытого инструмента: Hidden = true, всё остальное — обычный инструмент.</summary>
public abstract class HiddenTool : ToolBase {
    public override bool Hidden => true;
}

/// <summary>v0.13.8: a supported tool that is not in tools/list; it answers by name like any listed tool.</summary>
public abstract class ByNameTool : ToolBase {
    public override bool Unlisted => true;
}

public sealed class ToolRegistry {
    readonly Dictionary<string, ITool> _byName = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, HashSet<string>> _knownArgs = new(StringComparer.OrdinalIgnoreCase);
    public void Register(ITool tool) => _byName[tool.Name] = tool;

    public ToolsListResult ListTools() => new() {
        Tools = _byName.Values.Where(t => !t.Hidden && !t.Unlisted).Select(t => new ToolInfoDto {
            Name = t.Name,
            Description = t.Description,
            InputSchema = JsonDocument.Parse(t.InputSchemaJson).RootElement.Clone(),
        }).ToArray(),
    };

    public async Task<string> CallAsync(string name, JsonElement? args, CancellationToken ct) {
        if (!_byName.TryGetValue(name, out var tool))
            throw new KeyNotFoundException($"Неизвестный инструмент '{name}'. Доступны: {string.Join(", ", _byName.Values.Where(t => !t.Hidden).Select(t => t.Name))}");
        if (args is { ValueKind: JsonValueKind.Object } a) RejectUnknownArgs(tool, a);
        if (tool.Hidden) {
            Infra.Log.Info($"deprecated:{name} — скрытый инструмент вызван по имени (нулевая телеметрия, кандидат на удаление #22)");
            var result = await tool.ExecuteAsync(args ?? default, ct);
            return "{\"deprecated\":true,\"note\":\"hidden from tools/list (zero live usage, issue #22); will be removed — migrate now\",\"result\":" + result + "}";
        }
        return await tool.ExecuteAsync(args ?? default, ct);
    }

    /// <summary>
    /// v0.13.7: an unknown argument is an error with a hint, not a silent default. insert_after(new_text=...) used to
    /// answer "nothing to insert" with isError=false: its parameter is called text. Names starting with '_' belong to
    /// the protocol envelope and are ignored.
    /// </summary>
    void RejectUnknownArgs(ITool tool, JsonElement args) {
        if (!_knownArgs.TryGetValue(tool.Name, out var known)) {
            using var doc = JsonDocument.Parse(tool.InputSchemaJson);
            known = doc.RootElement.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object
                ? new HashSet<string>(props.EnumerateObject().Select(p => p.Name))
                : [];
            _knownArgs[tool.Name] = known;
        }
        string[] foreign = [.. args.EnumerateObject().Select(p => p.Name).Where(n => !n.StartsWith('_') && !known.Contains(n))];
        if (foreign.Length == 0) return;
        string name = foreign[0];
        string? guess = known.Count == 0 ? null : known.MinBy(k => Levenshtein(k, name));
        if (guess is not null && Levenshtein(guess, name) > Math.Max(2, name.Length / 2)) guess = null;
        throw new ToolException(ToolException.InvalidArgs,
            $"unknown argument '{name}'{(foreign.Length > 1 ? $" (+{foreign.Length - 1} more)" : "")} for {tool.Name}" +
            (guess is null ? "" : $" (did you mean '{guess}'?)") + $" (takes: {string.Join(", ", known)})");
    }

    /// <summary>Edit distance: enough to pick the closest declared name for "did you mean".</summary>
    static int Levenshtein(string a, string b) {
        if (a == b) return 0;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++) {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}

public static class ArgsExtensions {
    public static string GetString(this JsonElement a, string name, string defaultValue = "") =>
        a.ValueKind == JsonValueKind.Object
        && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()! : defaultValue;

    public static string? GetNullableString(this JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object
        && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    public static int GetInt(this JsonElement a, string name, int defaultValue) =>
        a.ValueKind == JsonValueKind.Object
        && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)
            ? n : defaultValue;

    public static int GetRequiredInt(this JsonElement a, string name) {
        if (a.ValueKind == JsonValueKind.Object
            && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n))
            return n;
        throw new ArgumentException($"missing required integer argument '{name}'");
    }

    public static bool GetBool(this JsonElement a, string name, bool defaultValue = false) {
        if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v)
            && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False))
            return v.ValueKind == JsonValueKind.True;
        return defaultValue;
    }
}
