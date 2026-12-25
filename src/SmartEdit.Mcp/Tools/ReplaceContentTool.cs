using System.Text;
using System.Text.Json;
using SmartEdit.Mcp.Core;
using SmartEdit.Mcp.Rpc;

namespace SmartEdit.Mcp.Tools;

/// <summary>
/// v0.9.1 (внешний dogfooding-отчёт): замена ТОЧНОГО текста без номеров строк — сила SmartEdit
/// (сессии, контекст-экономия, диагностики) + безопасность старого byte-exact Edit. Текст обязан
/// встречаться РОВНО один раз: 0 → not_found, >1 → ambiguous_match со списком строк (расширь
/// сниппет окружающими строками). Многострочный, частичные строки (совпадение может начинаться/
/// заканчиваться посреди строки — окружение сохраняется). Скан и применение — под одним док-локом;
/// ожидаемые строки передаются как expect_old-якорь.
/// </summary>
sealed class ReplaceContentTool : ToolBase {
    public override string Name => "replace_content";
    public override string Description =>
        "Replace an EXACT text snippet, no line numbers. It must be unique in the file: 0 hits = not_found, 2+ = ambiguous_match (widen the snippet or set start_line/end_line). replace='' deletes the snippet.";
    public override string InputSchemaJson => """
        {"type":"object","properties":{
          "session_id":{"type":"string"},
          "path":{"type":"string"},
          "find":{"type":"string","description":"exact current text; may span lines"},
          "replace":{"type":"string"},
          "start_line":{"type":"integer","description":"scan from this line"},
          "end_line":{"type":"integer","description":"scan up to this line"},
          "expected_rev":{"type":"integer"},
          "dry_run":{"type":"boolean"}
        },"required":["find","replace"]}
        """;

    public override async Task<string> ExecuteAsync(JsonElement args, CancellationToken ct) {
        var att = Sessions.Resolve(args.GetNullableString("session_id"), args.GetNullableString("path"));
        var s = att.Doc;
        string find = args.GetString("find");
        string replace = args.GetString("replace");
        if (find.Length == 0)
            throw new ToolException(ToolException.InvalidArgs, "find must not be empty — for a literal rename use replace_all");
        bool dryRun = args.GetBool("dry_run");
        int expectedRev = args.GetInt("expected_rev", att.LastSeenRev);
        string[] fl = find.Replace("\r\n", "\n").Split('\n');
        string[] rl = replace.Replace("\r\n", "\n").Split('\n');
        int scopeFrom = Math.Max(1, args.GetInt("start_line", 1));   // v0.9.3: сужение скопа для бойлерплейта
        int scopeTo = args.GetInt("end_line", 0);                     // 0 = до конца файла

        var outcome = await LockedAsync(s, () => {
            // скан под локом: список вхождений (startLine, endLine, prefixLen, lastConsumed)
            var hits = new List<(int Start, int End, int Prefix, int Consumed)>();
            int lim = scopeTo > 0 ? Math.Min(scopeTo, s.TotalLines) : s.TotalLines;
            if (scopeFrom > lim) throw new ToolException(ToolException.InvalidRange, $"empty scope: start_line {scopeFrom} > end_line {lim}");
            for (int i = scopeFrom; i <= lim && hits.Count <= 10; i++) {
                string line = s.GetLineText(i);
                if (fl.Length == 1) {
                    int pos = 0;
                    while (hits.Count <= 10 && (pos = line.IndexOf(fl[0], pos, StringComparison.Ordinal)) >= 0) {
                        hits.Add((i, i, pos, pos + fl[0].Length)); // consumed = позиция конца сниппета в строке
                        pos += fl[0].Length;
                    }
                } else if (fl[^1].Length == 0) {
                    // v0.13.8: the snippet ends with a line break. Its last line is a whole line and the match runs to
                    // the end of it; the next line is not part of the match (it may not exist at all).
                    if (!line.EndsWith(fl[0], StringComparison.Ordinal)) continue;
                    int last = i + fl.Length - 2;
                    if (last > lim) continue;
                    bool ok = true;
                    for (int m = 1; m < fl.Length - 2 && ok; m++)
                        if (s.GetLineText(i + m) != fl[m]) ok = false;
                    if (ok && last > i && s.GetLineText(last) != fl[^2]) ok = false;
                    if (ok) hits.Add((i, last, line.Length - fl[0].Length, -1)); // -1: the match consumed the line break
                } else {
                    // первая строка сниппета кончается концом строки i; средние — точные строки; последняя — префикс строки i+k
                    if (!line.EndsWith(fl[0], StringComparison.Ordinal)) continue;
                    int last = i + fl.Length - 1;
                    if (last > lim) continue; // вхождение должно целиком лежать в скопе
                    bool ok = true;
                    for (int m = 1; m < fl.Length - 1 && ok; m++)
                        if (s.GetLineText(i + m) != fl[m]) ok = false;
                    if (ok && !s.GetLineText(last).StartsWith(fl[^1], StringComparison.Ordinal)) ok = false;
                    if (ok) hits.Add((i, last, line.Length - fl[0].Length, fl[^1].Length));
                }
            }
            if (hits.Count == 0)
                throw new ToolException("not_found",
                    $"snippet not found{(scopeTo > 0 ? $" in lines {scopeFrom}..{lim}" : "")} — copy it exactly from a fresh show/find (whitespace/indentation matter; the file may have changed)");
            if (hits.Count > 1)
                throw new ToolException("ambiguous_match",
                    $"snippet occurs {hits.Count} times: lines {string.Join(", ", hits.Take(10).Select(h => h.Start))} — " +
                    "extend it with surrounding lines, or narrow the scope with start_line/end_line");
            var (start, end, prefix, consumed) = hits[0];
            int tailLine = end;
            string tail;
            if (consumed < 0) {
                // v0.13.8: the match ended with a line break; only a replacement without one joins the next line
                tail = rl[^1].Length > 0 && end < s.TotalLines ? s.GetLineText(++tailLine) : "";
            } else tail = s.GetLineText(end)[consumed..];
            string expectOld = string.Join("\n", Enumerable.Range(start, tailLine - start + 1).Select(s.GetLineText));
            if (tailLine > start && s.GetLineText(tailLine).Length == 0) expectOld += "\n"; // a blank last line must survive the anchor round trip
            // новый текст диапазона: префикс + замена + хвост последней строки
            var sb = new StringBuilder().Append(s.GetLineText(start), 0, prefix).Append(rl[0]);
            for (int m = 1; m < rl.Length; m++) sb.Append('\n').Append(rl[m]);
            sb.Append(tail);
            return s.ReplaceLines(start, tailLine, sb.ToString(), expectedRev, dryRun, expectOld, att.Id);
        });
        att.LastSeenRev = outcome.Rev; // v0.9: ответ доставил состояние
        return Json(new MutationResult {
            Rev = outcome.Rev, TotalLines = outcome.TotalLines, Diff = outcome.Diff, DryRun = outcome.DryRun,
            Brackets = outcome.Brackets?.ToArray(),
            Recovered = outcome.Recovered, Intervening = outcome.Intervening?.ToArray(),
            Diagnostics = outcome.Diags?.Select(d => new DiagDto { Line = d.Line, Code = d.Code, Message = d.Message }).ToArray(),
            Unsaved = s.Dirty, // v0.9.3: применено в RAM, НЕ сохранено — не забудь save(path)
            Blind = outcome.Blind, // #5
        }, RpcJson.Wire.MutationResult);
    }
}
