# SmartEdit MCP

**A safety-first text editor for LLM coding agents.** A zero-dependency [Model Context Protocol](https://modelcontextprotocol.io) stdio server: a **token-budgeted project map** (learn an architecture in one call), edits by **line number** (no byte-exact `old_string` to drift), **syntax-gated saves** (broken code never hits the disk), atomic multi-edit and multi-file transactions, undo, multi-agent collaboration — all with **range reads and diff responses**, so you never pay the whole file in tokens. Works with any MCP client: **ZCode, Claude Desktop, Cursor, Windsurf, Cline**, anything that speaks stdio MCP.

> **For big files, not for everything.** Each turn with this server connected costs about 1.7k tokens for its tool list, against roughly 240 for the built-in Read and Edit. Measured on the same edits (tool data only, tokens):
>
> > | One edit in a 1,040-line file | 19,218 | 6,395 |
> | Five edits in the same file | 20,218 | 9,304 |
> | One edit in a 50-line file | 739 | 6,235 |
>
> Every turn with this server connected costs about 1.7k tokens more than a turn with the built-in tools, so SmartEdit pays for itself only when it saves a whole-file read. One edit breaks even at about 330 lines (430 with a search first), a series of five at about 430. Rule of thumb: under ~300 lines use the built-in Edit; above it, use SmartEdit. The derivation is in [Token economy](#token-economy--the-honest-version). Details in [Token economy](#token-economy--the-honest-version).

[![Version](https://img.shields.io/badge/version-v0.13.8-blue)](https://github.com/ERambler/MCP-SmartEdit/releases)
[![CI](https://img.shields.io/badge/CI-build%2Bsmoke-green)](https://github.com/ERambler/MCP-SmartEdit/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10-purple)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![MCP](https://img.shields.io/badge/MCP-stdio%20server-orange)](https://modelcontextprotocol.io)
[![Selftest](https://img.shields.io/badge/selftest-363%20checks%20ALL%20PASS-brightgreen)](#verification)

## The pain it kills

You gave an agent a 1500-line legacy file. It reads the whole thing (**12k tokens**), edits line 4500 — wait, that's a *different* file — it re-reads, `old_string` no longer matches, retry, retry, and then it saves code that **doesn't even parse** and walks away to run tests against the wrong disk state. Three failure classes, one root cause: the built-in editor is a text replacer with no memory, no validation and no idea of *lines*.

```text
built-in Edit            agent recomputes the file → old_string drifts → rejected → tokens burned
                         saves broken syntax → tests run against broken code → debug spiral
                         "understand the project" = read 6 files whole → 80k tokens before line 1 is edited
SmartEdit                tree(path) → ONE token-budgeted skeleton: types, inheritance, path:line anchors
                         find → show → replace_lines(41..52, "...") → save → syntax_gate
                         nothing to mismatch; broken code is REFUSED at the disk boundary
```

## Where it beats the built-in Edit (files above ~300 lines)

| Built-in Edit / str_replace / apply_patch | SmartEdit |
|---|---|
| byte-exact `old_string` that **drifts** after summarization | addresses lines by **number**, one integer rev guard + optional `expect_old` anchor |
| reads whole file to edit it | `show`/`find` read **ranges**; mmap up to ~2 GB UTF-8 |
| response = the new file (or silence) | response = unified **diff** + bracket diagnostics + rev |
| saves anything, including broken syntax | **syntax gate**: saves that introduce *new* parse errors are refused (`gateErrors[]` name the missing token) |
| last writer wins — silent clobber | named-offender conflicts, provably-safe auto-recovery, `peers_dirty`, cross-process mutex |
| no undo, no audit | **undo** (undo×2 = redo), shared journal every agent can grep |
| one edit at a time | atomic `edit_batch` (200 edits), multi-file transactions, replayable **recipes** |
| "understand the codebase" = whole-file reads | **`tree(deep)`** — one token-budgeted skeleton: types + inheritance edges `Base(file:line)` + top members, exact `path:line` anchors |

## Token economy — the honest version

What actually saves tokens on large files:

- **A small tool list** (v0.13.8): the manifest is paid on every turn. 21 tools with full prose cost 4,087 tokens a turn; one-line descriptions, schemas without boilerplate and a 14-tool list bring it to 1,487, and the startup instructions went from 340 to 255 (same tokenizer as the UTF-8 numbers below). Seven more tools answer by name.
- **Range reads instead of whole-file reads**: `show(start, end, max_chars)` reads exactly the lines you edit. Editing line 4500 of a 10k-line file never pays for lines 1–4499.
- **`find` returns edit-ready spans**: hits carry a `span {start, end}` + snippet — you edit the span directly, no follow-up `show` round-trip.
- **`tree(deep)` — the orientation pass in one call** (v0.13.2): an aider-style project skeleton instead of reading files whole — types with inheritance edges (`ToolBase(src/…/ToolBase.cs:13)`), top members with doc lines, `path:line` anchors in `show`/`replace_lines` coordinates. `budget_tokens` caps the skeleton (default 2048); the file inventory is always complete and the tail is honest (`… +N types`). Parsed by the same built-in tree-sitter the gate uses; mtime-cached (warm re-render ≈ ms).
- **`code_outline` rides along with `open`** (by name): top-50 symbols with line numbers for files ≤5k lines — the "read the tree → read the file" ceremony collapses into one call.
- **Diff responses**: every mutation returns a unified diff (±3 lines context), not the file. An insertion above 12 lines is summarized (`… [+N lines omitted]`) — you just wrote those lines: a 150-line insert 44,295 → 520 tokens (v0.13.7).
- **`replace_content`**: exact-text anchors, no line math → fewer failed calls, fewer re-reads.
- **RAM staging**: edits accumulate in memory, `save` is explicit and rare — intermediate states cost zero round-trips.
- **Text as is, in UTF-8** (v0.13.7): non-ASCII text is no longer spelled out as `\uXXXX` escapes. Same requests sent to v0.13.6 and v0.13.7 on Russian-commented source, tokens counted with a public tokenizer as a proxy: a 41-line `show` 1777 → 1016, a `find` with context 1684 → 586, a one-line edit 1591 → 302.

### Rules that save tokens

Measured with real calls on a 1,212-line C# file and a 349-file C# project (tool data only, a public tokenizer as a proxy):

| Rule | Without | With |
|---|---|---|
| Two or more edits in one file go in **one `edit_batch`** | five single edits: 23.4k | 6.5k (−72%) |
| Learn a project with **one `tree(path)`**, not by listing folders and reading files | file listing of 1,267 files: 47.4k | 13.5k (−71%) |
| Files under ~300 lines stay on the **built-in Read/Edit** | 0.7k for a 50-line file | about 6.2k through SmartEdit |

An `edit_batch` answer costs about 130 tokens per edit, while every extra single edit costs a fresh `show` and two more turns (about 4k). `tree` is worth one call per project: the flat file list alone is 12.2k, the code skeleton on top of it comes almost free.

The **syntax gate** on `save` is not priced in tokens: it prevents a broken save from reaching the build at all, which otherwise costs at least a build run, an error read and a repeat edit.

**Bottom line:** SmartEdit is not a cheaper editor for everything. It is cheaper where it replaces a whole-file read or many turns: big files, several edits in one file, and the first look at a project. Everything else is cheaper with the built-in tools.

### Break-even: where the numbers come from

The comparison counts tool data only (a public tokenizer used as a proxy), not full agent runs.

- **Reading a whole file costs about 18 tokens per line** (1,040-line C# file: 18,728).
- **A SmartEdit turn costs about 1,742 tokens before any work**: 1,487 for the tool list plus 255 for the startup instructions, both sent on every turn. A built-in Read/Edit turn costs about 240.
- **The work itself is small and does not grow with the file**: a 40-line `show` is 889, an edit answer 280, a `find` 47.

So for a file of N lines:

```text
SmartEdit = work + turns x 1,742
built-in = 18 x N + 10 per edit + turns x 240
```

| Case | SmartEdit turns | Built-in turns | SmartEdit saves from |
|---|---|---|---|
| One edit, lines already known (`show`, edit, `save`) | 3 | 2 (Read, Edit) | ~330 lines |
| One edit after a `find` | 4 | 2 | ~430 lines |
| Five edits in one file (`find`, `show`, `edit_batch`, `save`) | 4 | 6 | ~430 lines |

What the model leaves out: it assumes the built-in path never re-reads and never has a rejected edit, so real break-evens sit a bit lower; 18 tokens per line is for commented C# (dense code moves the line down, sparse configs up); it prices tokens only, not the syntax gate or stale-line protection.

**Field-checked** (dogfood pilot on this very repo, 73 files / 558 KB; payload-based estimate, n=1): orienting with built-in habits (list + grep + 4 file reads) cost **6 calls ≈ 8.9K tokens and covered 5% of the files**; `tree(deep)` cost **1 call ≈ 2.5K tokens and covered 100%** — every file, ~80 types in-skeleton with inheritance resolved and doc lines, honest tail for the rest. Reaching the same coverage without the map means reading the whole tree ≈ **~140K tokens — ≈ 50× on the orientation pass**. The map is a navigator, not a replacement for reading the lines you're about to edit — those `show` reads stay.

What is *not* a token feature (so we don't claim it): the piece-table/mmap engine is **memory and speed** economy (flat RAM on 300 MB files, <1 ms per call) — it makes the editor possible, it doesn't shrink your prompt.

How to verify instead of trusting us: tokens-per-task (SmartEdit vs your built-in Edit on the same change), tool-calls-to-done, and edit success rate are all measurable from the shared journal (`log` tool greps itself). We dogfood daily; **post your numbers, we'll post ours**.

## The safety layer

1. **Syntax gate on `save`** (built in, no Node/Roslyn/plugins): `.cs .js .ts .tsx .py .sh` via tree-sitter, plus `.json` and the XML family (`.xml .xaml .csproj .props .targets .config .resx .svg`) via the built-in .NET parsers (well-formedness; DTD/XXE disabled; JSON comments and trailing commas tolerated) — a save that introduces **new** syntax errors vs baseline is refused with `syntax_gate`; pre-existing errors never block; a moved error isn't "new" (fingerprints, not coordinates); `missing ';' at 2:14` tells you exactly what to fix; `force=true` is the conscious override and still reports what slipped through.
2. **Anchors against your own wrong math**: `expect_old` (exact current text of the range) catches miscounted lines *before* the edit applies; `ambiguous_match`/`not_found` make text anchors unambiguous.
3. **Atomicity**: `edit_batch` — 200 edits, all validated before any apply, bottom-up (no shift math); `edit_transaction` — the same across files; `recipe_apply` — replay a saved refactor across N files with locate-all-then-apply semantics (divergence = precise report, nothing touched).
4. **Recovery**: stale-rev auto-recovery re-applies your edit *only when provably safe* (anchor intact or range untouched, shifts tracked); otherwise a structured `stale_conflict` with the current text and a retry hint. `undo` — compensating mutations, peer-safe.
5. **Collaboration guards**: one document per path, peers listed in `open`, conflicting edits name the offender, `peers_dirty` on save, cross-process mutex (two servers never clobber each other), a DIRTY file is OS-protected from external writes until you save. **Lifecycle is automatic** (v0.13.2): clean sessions never hold files between calls and self-evict when idle (30 min) or over the 16-document LRU cap — dirty ones are never evicted; `close` is a hidden manual valve, not a ritual.
6. **File birth inside the gate** (v0.12): `create(path, content)` — a phantom RAM session, nothing on disk until `save`, advisory syntax check of the seed right in the response, first save gates hard.
7. **Crash safety**: save = temp file + atomic rename (+ `.smartedit-bak`); unsaved work is shadowed to disk; encodings (cp1251/UTF-16) round-trip — `save` keeps the original encoding by default.

## The 60-second tour

```jsonc
tree(path: "C:\\src\\project")                                  // FIRST: skeleton, inheritance, path:line anchors
// -> { deep: true, map: "src/app (38 files, 8.6K ln)\n  Core/EditSession.cs:7 [1032]…" }

// path-first: no open ceremony, every tool takes path directly
show(path: "C:\\src\\BigFile.cs", start: 41, end: 52)          // range read, numbered lines
find(path, regex: "EditSession\\(", context: 2)                 // hits with spans → edit without re-reading
replace_lines(path, start: 41, end: 52, new_text: "...",
              expect_old: "...exact current text...")           // anchored, atomic
// -> { rev: 1, diff: "@@ ...", diagnostics: [], unsaved: true } // bracket-clean proof, nag until save
save(path)                                                       // syntax gate runs HERE
// -> { gate: "pass" }  ...or syntax_gate with gateErrors[] if you broke something

edit_batch(path, edits: [ {start:10,end:12,new_text:"...",expect_old:"..."},
                          {start:900,end:899,new_text:"inserted"} ])  // 200 max, all-or-nothing
undo(path, n: 1)                                                 // compensating edit
create(path: "C:\\src\\New.cs", content: "class N { }")          // phantom until save
recipe_apply(name: "priv-to-readonly", params: {...}, paths: [...]) // zero-token replay, N files
```

Every error is JSON with a machine `kind` (`stale_rev`, `anchor_mismatch`, `syntax_gate`, `disk_conflict`, `peers_dirty`…) plus `current_rev` and a retry hint — branch on kinds, never parse prose.

## Performance (measured on the release binary)

| Operation | Result |
|---|---|
| Cold start to full `tools/list` (R2R single-file) | **~220 ms** |
| `open` 300 MB / 4.9 M lines (parallel line index) | **1.2 s** |
| `find` regex over 300 MB | **0.6 s** |
| `save` 300 MB (streamed, xxHash64 on the fly) | **1.5 s** |
| Syntax gate, typical file (tree-sitter, lazy grammars) | **0.2–30 ms** |
| `tree(deep)` full-project skeleton, 73 files — cold (incl. process boot + parsing all files) | **0.76 s**; warm re-render ≈ ms (mtime cache) |
| Typical tool call | **< 1 ms** server-side (ms-precision in the journal) |

Memory stays flat on giants: memory-mapped base + piece-table edits; `save` streams.

## Install

**v0.12.1+ ships Native AOT builds — zero runtime dependencies.** Primary artifact: `SmartEdit-AOT-win-x64-vX.Y.Z.zip` (~10 MB exe + grammar dlls, self-contained native binary). For Ubuntu: a `.deb` package. A slim framework-dependent zip (~1.4 MB exe, needs [.NET 10](https://dotnet.microsoft.com/download/dotnet/10.0)) stays as an alternative.

| Artifact | OS | Size | Needs |
|---|---|---|---|
| `SmartEdit-AOT-win-x64-*.zip` | Windows x64 | ~10 MB + dlls | nothing |
| `smartedit-mcp_*_amd64.deb` | Ubuntu x64 | ~12 MB | nothing (CI-tested on Ubuntu 24.04; **not yet field-tested** — honest) |
| `SmartEdit-win-x64-*.zip` | Windows x64 | ~1.4 MB + dlls | .NET 10 runtime |

> `exe smoke` (live-server suite) is framework-dependent-build only — under Native AOT it prints an honest refusal (reflection JSON); `selftest` runs fully everywhere, including AOT and Ubuntu.

### Option A — one-liner for agents (PowerShell)

```powershell
irm https://raw.githubusercontent.com/ERambler/MCP-SmartEdit/main/install/install.ps1 | iex
```

Downloads the latest release to `%LOCALAPPDATA%\SmartEdit\bin`, runs the selftest, prints ready-to-paste client configs. If it finds a host skills folder (`~/.zcode/skills`, `~/.claude/skills`), it also drops the companion [skill](skills/zcode-smartedit/SKILL.md) there (delete the `smartedit` folder to uninstall). Either way, the usage lifecycle ships protocol-native in the `initialize` response (`instructions`) — no files needed for it.

### Option B — manual

1. Download the artifact you want from [Releases](https://github.com/ERambler/MCP-SmartEdit/releases), unzip (e.g. into `%LOCALAPPDATA%\SmartEdit\bin`; Ubuntu: `sudo dpkg -i smartedit-mcp_*_amd64.deb`, binary at `/usr/bin/smartedit-mcp`)
2. Sanity check: `SmartEdit.Mcp.exe selftest` — must print `ALL PASS` (works on the AOT build and on Ubuntu too)
3. Register with your MCP client (below)

### Client configs

```jsonc
// ZCode: ~/.zcode/cli/config.json          // Claude Desktop: %APPDATA%\Claude\claude_desktop_config.json
{ "mcp": { "servers":  { "smartedit": { "command": "C:\\Users\\YOU\\AppData\\Local\\SmartEdit\\bin\\SmartEdit.Mcp.exe" } } } }
// Cursor / Windsurf / any stdio client: same shape under mcpServers
```

- New server registration = **new chat session** (no hot reload). The exe is locked while a session uses it — close chats or `Stop-Process -Name SmartEdit.Mcp` before upgrading (or click OK on the built-in update dialog).
- Optional companion skill (usage protocol: when-SmartEdit vs when-Edit, the find→show→replace loop): copy [`skills/zcode-smartedit/SKILL.md`](skills/zcode-smartedit/SKILL.md) to `~/.zcode/skills/smartedit/SKILL.md`. Authoring your own for another client? [`skills/README.md`](skills/README.md) is a field-tested guide.

### Environment variables

| Variable | Effect |
|---|---|
| `SMARTEDIT_DATA_DIR` | data dir (default `%LOCALAPPDATA%\SmartEdit`); the shared journal `mcp.log` lives there |
| `SMARTEDIT_LOG=debug` | verbose protocol logging (method/id/size only — payloads never enter the journal) |
| `SMARTEDIT_TELEMETRY=off` | disable telemetry (`tool … → ok` lines); errors keep being logged — that's diagnostics |
| `SMARTEDIT_NO_UPDATE_CHECK=1` | disable the startup update check |

## Verification

- **363 selftest checks** (exit 0/1, CI gate on every push): five-language literal fixtures, anchored diagnostics, stale-recovery scenarios, save-torture (byte-exact disk verification after every save), the piece-table corruption regression, `create` semantics, encodings, collaboration, undo, session-eviction locks (idle/cap/never-dirty/re-open), tree-map locks (inheritance edges, budget tail, auto-fallback, mtime cache, junk skip, DTO folding), 300 MB big-file flow, full protocol round-trip, corpus fuzz (every repo .cs file must pass the audit).
- **70 live smoke checks** (~1 s, CI gate on build *and* on the published release binary): real server over stdio, every tool happy-path + edges, plus a **drunk-LLM pack** — wrong line math, ancient revs, hallucinated session ids, garbage-typed args, 50K-char edits, double-edits. The server must help, not crash.
- Per-call milliseconds are written to the shared journal — audit performance yourself.

## Milestones

Brief — the full history lives in [CHANGELOG.md](CHANGELOG.md).

- **v0.13.8** — the tool list goes on a diet: 21 → 14 listed tools, 4,087 → 1,487 tokens per turn; seven tools stay supported by name, startup instructions 340 → 255; `replace_content` handles a snippet that ends in a line break
- **v0.13.7** — answers speak UTF-8 as is (2–6× fewer tokens on non-English text), large insertions are no longer echoed back, `show` clamps `end` instead of failing, unknown arguments get a hint instead of a silent no-op
- **v0.13.6** — session budget 32 → **128**; `close` and `sessions` return to the manifest — agents can SEE and manage their sessions (#38)
- **v0.13.5** — the syntax gate extends to **JSON and the XML family** (`.json`, `.xml`, `.xaml`, `.csproj`, …) via built-in .NET parsers — no new grammars or natives; +8 selftest locks (331 total)
- **v0.13.4** — implied target for weak models (#36): no `session_id`/`path` + exactly one open document = that document (single-document fallback; 2+ → honest `ambiguous_target`)
- **v0.13.3** — `tree(deep)` polish: own junk (`.smartedit-bak` etc.) never in the map, trivial DTO props folded out of the skeleton budget, deep response carries no dead fields
- **v0.13.2** — **`tree(deep)`**: the project map is the first call (tree-sitter skeleton, inheritance edges `Base(file:line)`, `path:line` anchors, token budget); session lifecycle automated (idle/cap auto-evict, dirty never); `close` hidden — manifest **19 tools**
- **v0.13.1** — structural refactor: segments (Core/Rpc/Tools/Infra/Testing), one tool = one class = one file, `ToolBase`
- **v0.13.0** — deprecation wave #32 phase 1: 7 zero-use tools hidden from `tools/list` (27→20), by-name calls live with a wrapper
- **v0.12** — `create()`: file birth inside the syntax gate (phantom RAM session, disk untouched until save)
- **v0.11** — `recipe_save`/`recipe_apply` (replayable refactors, `{{param}}` anchors); attention tracking (`blind` warnings on unseen-range edits); **#29 root cause fixed** (piece-table slice reads — every path now sees the same document, locked by regression tests)
- **v0.10** — built-in **tree-sitter syntax gate** on save (.cs/.js/.ts/.tsx/.py/.sh); live smoke suite in CI
- **v0.9** — path-first API (the `open` ritual is dead); multi-file `edit_transaction`; cross-process mutex; `replace_content`; corpus fuzz
- **v0.8** — honest literal-aware bracket diagnostics in every edit response; `help`; clean sessions never hold files
- **v0.7** — stale-rev auto-recovery, save-torture lock, telemetry hygiene

## Roadmap

Manifest is 14 tools (v0.13.8). Seven more are supported but not listed: `open`, `check`, `file_info`, `log`, `recipe_save`, `recipe_apply`, `recipe_list` answer by name with no deprecation wrapper, and are named in the startup instructions and in `help()`. Six deprecated ones (symbols/calc/convert/sync/help/edit_transaction — zero live use) still answer by name with a deprecation wrapper; `close` and `sessions` stay listed for session management (#38) after field data showed agents hitting the session budget. Map phase 2: cross-language anchors (API routes ↔ handlers ↔ `fetch` sites, tables ↔ models) — string anchors, no LSP. Next: a public tokens-per-task benchmark vs built-in editors. Known limits: Python indentation slips past the gate; HTML is not gated (lenient by nature); the XML-side gate is well-formedness only, not XAML semantics; Windows-first distribution.

## License

[MIT](LICENSE) © ERambler
