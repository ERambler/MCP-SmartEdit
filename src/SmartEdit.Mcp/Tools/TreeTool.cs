using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

sealed class TreeTool : ToolBase {
    public override string Name => "tree";
    public override string Description =>
        "Call FIRST. Project map: a code skeleton with types, members and path:line anchors (deep, default), or a flat file list when pattern/recent_hours is set. Not for file bodies: use show.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "path":{"type":"string","description":"directory"},
          "deep":{"type":"boolean","description":"default true: skeleton; false = flat file list"},
          "budget_tokens":{"type":"integer","description":"skeleton budget, default 2048"},
          "pattern":{"type":"string","description":"file glob filter; switches to the flat list"},
          "max_files":{"type":"integer","description":"default 1500"},
          "recent_hours":{"type":"integer","description":"files changed within N hours, newest first"}
        },"required":["path"]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        await Task.CompletedTask; // CPU-bound, без асинхронных ожиданий
        string root = args.GetString("path");
        if (root == "" || !Directory.Exists(root))
            throw new DirectoryNotFoundException($"directory not found: {root}");
        root = System.IO.Path.GetFullPath(root);
        string pattern = args.GetString("pattern", "*");
        int maxFiles = Math.Clamp(args.GetInt("max_files", 1500), 1, 5000);
        int recentHours = Math.Clamp(args.GetInt("recent_hours", 0), 0, 24 * 90);
        // #23: авто-откат deep при точечном запросе (pattern/recent_hours) — скелет не нужен
        bool deep = args.GetBool("deep", true) && pattern == "*" && recentHours == 0;

        if (deep) {
            int budgetTokens = Math.Clamp(args.GetInt("budget_tokens", 2048), 512, 8192);
            var map = MapBuilder.Render(root, budgetTokens);
            return Json(new TreeResult {
                Root = root,
                TotalFiles = map.FilesTotal,
                ListedFiles = map.FilesTotal,
                SkippedDirs = map.SkippedDirs,
                TotalBytes = map.TotalBytes, // #25: честно из сканера (0 выглядел ошибкой)
                Deep = true,
                Map = map.Text,               // карта сама и есть перепись — groups не сериализуется (#25)
                Groups = null,
            }, RpcJson.Wire.TreeResult);
        }

        var scan = ProjectScanner.Scan(root, pattern, maxFiles, recentHours);
        return Json(new TreeResult {
            Root = scan.Root,
            TotalFiles = scan.TotalFiles,
            ListedFiles = scan.TotalFiles,
            SkippedDirs = scan.SkippedDirs,
            TotalBytes = scan.TotalBytes,
            Deep = false,
            Groups = scan.Groups.Select(g => new TreeGroupDto {
                Namespace = g.Namespace,
                Files = g.Files.Select(f => new TreeFileDto { Path = f.Path, Lines = f.Lines, Bytes = f.Bytes, ModifiedUtc = f.ModifiedUtc }).ToArray(),
            }).ToArray(),
        }, RpcJson.Wire.TreeResult);
    }
}

public sealed class TreeResult {
    public string Root { get; init; } = "";
    public int TotalFiles { get; init; }
    public int ListedFiles { get; init; }
    public int SkippedDirs { get; init; }
    /// <summary>#25: null при deep — карта сама перепись (пустые группы и bytes=0 путали). Null не сериализуется.</summary>
    public long? TotalBytes { get; init; }
    public TreeGroupDto[]? Groups { get; init; } = [];
    /// <summary>#23 (v0.13.2): фактический режим — deep авто-откатывается при pattern/recent_hours.</summary>
    public bool Deep { get; init; }
    /// <summary>Скелет-карта (deep=true): каталоги, типы с рёбрами наследования, path:line якоря.</summary>
    public string? Map { get; init; }
}

public sealed class TreeGroupDto {
    public string Namespace { get; init; } = ""; // "" = без namespace / не C#
    public TreeFileDto[] Files { get; init; } = [];
}
public sealed class TreeFileDto {
    public string Path { get; init; } = "";
    public int Lines { get; init; }
    public long Bytes { get; init; }
    public DateTime? ModifiedUtc { get; init; } // заполняется только в recent-режиме tree
}
