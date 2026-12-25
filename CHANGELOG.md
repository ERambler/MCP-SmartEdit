# Changelog
## v0.13.8 (2025-12-25)

A smaller tool list. The manifest travels to the model on every turn, so its size is paid hundreds of times per session: 21 tools with full prose came to 4,087 tokens a turn (1,961 in descriptions, 2,126 in schemas). Numbers below use the same public tokenizer as v0.13.7, as a proxy.

- **One-line descriptions.** Each tool says what it does and the one thing that prevents misuse. The longer guidance (rev protocol, error kinds, the gate's file list) was not lost: it lives in `help()` and in the error payloads, which arrive exactly when needed.
- **Schemas without boilerplate.** `path` and `session_id` are no longer explained on every tool; optional flags speak for themselves. A short hint stays only where a name is ambiguous (`end = start-1` inserts, `force` overwrites). Descriptions 1,961 → 457, schemas 2,126 → 1,030.
- **Seven tools left the list and stay fully supported by name**: `open`, `check`, `file_info`, `log`, `recipe_save`, `recipe_apply`, `recipe_list`. They are not deprecated — no wrapper, no warning — and the startup instructions and `help()` name them, so an agent can still find them (the lesson of #38: a hidden tool nobody names is a tool that does not exist). Manifest 21 → **14 tools, 4,087 → 1,487 tokens per turn**.
- **Shorter startup instructions**: 340 → 255 tokens; they also gained the list of by-name tools. Per turn, the fixed cost of the tool layer went from 4,427 to 1,742 tokens (−61%).
- **A ratchet** so it cannot grow back: selftest locks the list at 14 tools, caps the manifest at 7,500 characters, allows one or two sentences per description and short property hints.
- **`replace_content` understands a snippet that ends with a line break.** `find: "b\n"` used to grab the next line as well: `not_found` when the matched line was the last one, a false `anchor_mismatch` when the next line was blank. Now the last line of such a snippet is a whole line and the match stops at its end: a replacement that also ends with a line break swaps whole lines, one that does not joins the next line.
- **A blocked save quotes the broken lines.** A `syntax_gate` error used to name the row and the first 80 characters of the fragment, which hid breaks that sit at the junction of two lines (a missing ` +` between two string literals). Now it quotes the first line of the error, its last line and the next one, in `show` numbering.
- Locks (+13, total **364**), smoke 70.

## v0.13.7 (2026-12-25)

Quieter answers. A day of field use on a Russian-commented C#/XAML project produced a list of pains; this release takes the four that cost the most and break nothing.

- **Text leaves the server as UTF-8, not as `\uXXXX` escapes.** Tool results are JSON inside JSON, so the agent read every non-ASCII character as a six-character escape (and `<`, `>`, `&`, `+` too). The same requests sent to both versions, tokens counted with a public tokenizer as a proxy: a 41-line `show` 1777 → 1016, a `find` with context 1684 → 586, a one-line edit 1591 → 302. Characters outside the BMP (emoji) are put back as text as well. Control characters (CR/LF/TAB/ESC) stay escaped: one response is still one line.
- **Big insertions are no longer echoed back.** The agent has just written that text; a 150-line insert used to answer with the whole thing again — 44,295 tokens, now 520: up to 12 added lines = full diff, beyond that the first and the last 5 lines plus `[+N lines omitted]`. Removed lines are always shown in full; diff rows longer than 240 characters are cut.
- **`show` clamps `end` to the last line** instead of failing (`end 660 > total lines 657`); the response carries `eof:true` and the clamped `end`. An empty file answers with empty text. `start` past the end is a structured `invalid_range`; mutations keep the strict range check.
- **An empty insert is an error, not a "success".** `insert_after` with empty text used to bump the rev, mark the document dirty and write a shadow anyway.
- **Unknown arguments get an answer, not silence.** `insert_after(new_text=…)` answered "nothing to insert" with `isError:false` because its parameter is called `text`. Now: `invalid_args`, `unknown argument 'new_text' for insert_after (did you mean 'text'?) (takes: …)`. Names starting with `_` belong to the protocol envelope and are ignored.
- Locks (+19, total **351**), smoke 67 → **70**.

## v0.13.6 (2026-12-24)

- **Session budget 32 → 128 (#38)**: busy agents (many touched files + re-`open`s after context compaction) hit the old 32-attachment ceiling mid-task. Attachments are small objects — 128 is headroom, not a memory risk (documents stay bounded by the 16-doc LRU cap; DIRTY documents are never evicted).
- **`close` and `sessions` are back in the manifest** (19 → 21): the field showed that an agent which hits the budget has NO way to discover hidden tools. `close(path|session_id, discard?)` = free the budget / drop a connection / force-drop YOUR unsaved edits (shadow insurance); `sessions()` = who holds what. Still NOT a ritual: clean sessions auto-release (v0.8.2) and self-evict (#24) — these tools are for management, not ceremony. The `sessions` description also stopped claiming the pre-v0.8.2 FileShare.Read behavior. +1 selftest lock (40 attachments on one document — the old 32 would have refused) → **332 checks** + smoke 67.

## v0.13.5 (2026-12-13)

- **The syntax gate now covers JSON and the XML family** (`#37`): `.json`, plus `.xml`, `.xaml`, `.csproj`, `.props`, `.targets`, `.config`, `.resx`, `.svg` — via the **built-in .NET parsers** (`JsonDocument` / `XmlReader`), zero new grammars or natives, AOT-safe. Same contract as the tree-sitter side: fingerprint-baseline delta (old errors never block, moved errors aren't "new"), `gateErrors[]` with 1-based row:col, `force=true` override, `degraded` on engine failure, `skipped_too_large` above 4 MB. XXE hardening off by design (`DtdProcessing.Ignore`, `XmlResolver = null`); JSON comments and trailing commas are tolerated (the gate targets broken files, not style); the XML side is well-formedness only — XAML semantics (xmlns/types) stay out of scope. Advisory seed parse in `create()` covers the new extensions automatically. +8 selftest locks → **331 checks** + smoke 67, ALL PASS; verified live over stdio (broken JSON → `syntax_gate` block → fix → `gate: pass`).

## v0.13.4 (2026-11-18)

- **Implied target for weak models (#36)**: with no `session_id` and no `path` and exactly ONE document open, every tool resolves to that document (freshest attachment re-touched, the fallback is journaled); zero open documents → an actionable `unknown_session` ("pass path/session_id, or open(path) first"); 2+ open → an honest `ambiguous_target` with the count. Strong models are unaffected; an implied write can never mis-target (the 2+ case refuses instead of guessing). Found in the field: a 9B local model repeated an identical malformed `insert_after` 7 times without learning from structured errors. +4 selftest locks → **323 checks** + smoke 67, ALL PASS.

## v0.13.3 (2026-11-15)

**#35: tree(deep) polish** — three rough edges found by a live A/B pilot of v0.13.2 on this very repo (73 files). One pass, no contract changes.

- **The map no longer shows its own litter**: ProjectScanner skips `*.smartedit-bak` / `*.smartedit-shadow` / `*.smartedit-tmp` (mirroring .gitignore) — save-backups created during live editing no longer hang in the skeleton or count as a "language" (`smartedit-bak=2` in the census).
- **Trivial DTO properties no longer eat the skeleton budget**: an interesting member = a method/ctor/def, or has a doc, or is a non-DTO field/prop. Trivial ones (names from the DTO boilerplate set: Name/Description/Rev/TotalLines/Diffs/…, or a type that is a pure DTO without a single method) fold into the `… +N` tail. Format bonus: methods now always render with parentheses — `Count()` reads as behavior, not a field.
- **Deep response without dead fields**: `groups` is not serialized (the map IS the inventory), `totalBytes` is honest from the scanner (0 looked like an error).
- Locks (+5, total **319**): bak litter in the tree, pure-DTO folding, doc-method shown + trivial prop folded, raw deep-JSON without `groups` and with honest `totalBytes`.

## v0.13.2 (2026-11-15)

Two issues, one release train: **#33 tree(deep)** — the project map becomes the first call; **#34** — session lifecycle goes automatic. Extraction is tree-sitter (decision 2026-11-15: the parser already ships for the gate — bases/inheritance are tree nodes, not regex surgery; old SymbolScan scanners stay for open/symbols/goto).

- **`tree(deep: true)` — the default** (#33): ONE aider-style skeleton to understand a project instead of reading files whole —
  - types with **inheritance edges resolved to anchors** (`class OpenTool : ToolBase(src/SmartEdit.Mcp/Tools/ToolBase.cs:13)`); a global simple-name index, first-wins (navigation precision, not semantics);
  - top members with collapsed args + the first XML-doc/docstring line (`Save(force) — Saves things.`); files anchored `path:LINE` in show/replace_lines coordinates (saw it = edit it);
  - catalogs as the repo lies (single-child chains collapse: `src/SmartEdit.Mcp`), namespace chips, `langs: cs=42 py=1 …` header, per-catalog `uses:` edges (phase 1.5: who feeds on whom);
  - **`budget_tokens`** (default 2048, 512..8192): the skeleton is capped, the file inventory is ALWAYS complete, the tail is honest (`… +N types — raise budget_tokens | deep=false`);
  - **auto-fallback**: `pattern`/`recent_hours` are point queries — deep steps aside, the old flat list answers; `deep:false` is the explicit opt-out;
  - mtime+size cache per file (save bumps mtime → self-invalidating); files >2 MB keep the inventory, skip the skeleton; extractor never throws (grammar missing → empty map);
  - works on .cs/.ts/.tsx/.js/.py today; Java/C++/markup listed but not skeletonized (their grammars don't ship — fallback is the old scanner world).
- **Session lifecycle automated** (#34): clean documents self-evict — idle >30 min after the last touch, or over the 16-document LRU cap (eviction goes through the existing `Detach`, peers semantics intact; the journal gets `session:evict path=… reason=idle|cap`). **Dirty documents are never evicted** — unsaved work is sacred; the cap is soft when everything is dirty. Hygiene runs on every call, no timers. Path-first re-open after eviction starts fresh (rev from 0, empty undo history).
- **`close` is hidden** (#34, manifest 20 → **19**): the ritual is dead — clean sessions auto-release (v0.8.2) and auto-evict now. By-name calls live with the deprecation wrapper; the description says it straight: *usually unnecessary — use only to force-drop YOUR unsaved edits*.
- Surface updates: `tree` description rewritten ("Use this FIRST…"), first-call tip now leads with `tree(path)`, `help()` tool map + lifecycle lines updated, selftest's manifest check 20→19.
- New locks: **314 selftest checks** (+30: map invariants on a deterministic mini-repo in 3 languages, repo-level edges, budget/tail, fallback, mtime cache, eviction idle/cap/never-dirty/peers/re-open/close-shadow) + smoke 67.
- Housekeeping: `*.smartedit-bak` cleaned from the working tree.

## v0.13.1 (2026-11-15)

- **Structural refactor: segments + one tool per file** (no behavior changes, tool contracts and wire format untouched):
  - **Segments**: `Core/` (engine: document, session registry, analysis — no MCP, no tool JSON), `Rpc/` (transport + protocol dispatch), `Tools/` (27 tools), `Infra/` (paths/log/update), `Testing/` (SelfTest, Smoke — was in the project root). Dependency direction: `Program → Rpc → Tools → Core → Infra`;
  - **1 tool = 1 class = 1 file**: the 8 category files (EditTools.cs alone held 10 tools + helpers + registration = 549 lines) are dissolved into 27 per-tool files — editing a tool means opening exactly one file;
  - **OOP**: static `ToolOps` helper became `abstract ToolBase` (protected `Json`/`LockedAsync`/`Locked`/`CompileRegex`); `HiddenTool : ToolBase`; all 27 tools inherit the base instead of re-implementing `ITool`;
  - **Colocation**: each tool's result DTO lives in its file; truly shared DTOs (PeerDto, MutationResult, DiagDto, GateErrorDto, BatchResult, SymbolDto) in `Tools/SharedDtos.cs`; session registry (`Sessions`/`Attachment`/`Presence`) moved Tools→Core (it is engine state); EditSession's 8 model records extracted to `Core/SessionModel.cs`;
  - **Accessors**: result DTOs `{get;set;}` → `{get;init;}` (only `SavedOk`/`SaveError` keep `set` — genuinely mutated after save); `Attachment.LastSeenRev`/`LastSeenRev`/`LastSeen` public fields → properties with `internal set`; `SyntaxGate.Engine` required fields → `required {get;init;}`. `LexerState` intentionally stays a field-based state machine;
  - registration centralized: `EditToolsRegistration.RegisterEditTools` (registered everything, name lied) → `Registration.RegisterAllTools`.

## v0.13.0 (2026-11-14)

- **Deprecation wave #32, phase 1** (telemetry-driven: 7 tools, 0 live calls in ~1800): `symbols`, `calc`, `convert`, `sync`, `help`, `sessions`, `edit_transaction` are **hidden from `tools/list`** — the manifest shrinks 27 → 20. Nothing is deleted:
  - calling a hidden tool BY NAME still works — the response is wrapped in `{deprecated:true, note:"…migrate now", result:<original>}` and the shared journal logs `deprecated:name` (phase 2 in v0.13+ will delete by this telemetry);
  - safety net is deliberate (design review): `undo` (4 calls) and `check` (15) stay visible — frequency is not the metric for insurance;
  - `edit_transaction` mechanics remain the engine inside `recipe_apply` — only the public duplicate is hidden.
- Mechanism: `ITool.Hidden` (default-interface member, false), `HiddenTool` base class for the 7, `ToolRegistry` filters the manifest and wraps hidden calls; unknown-tool errors now list only visible names.
## v0.12.1 (2026-11-14)

- **Native AOT builds ship as the PRIMARY artifact** (audit follow-up: "nobody installs .NET to try a text editor"):
  - `SmartEdit-AOT-win-x64-*.zip` — self-contained native binary (~10 MB exe + grammar dlls), **zero runtime dependencies**; validated by CI: full selftest (including the tree-sitter syntax gate via P/Invoke) runs ALL PASS on the AOT binary;
  - `smartedit-mcp_*_amd64.deb` — Ubuntu package (Native AOT linux-x64 + tree-sitter .so, `/usr/bin/smartedit-mcp`). **CI-tested on Ubuntu 24.04 — selftest ALL PASS on a real Ubuntu runner; not yet field-tested** (honest);
  - the slim framework-dependent zip stays as an alternative for machines that already have .NET 10.
- csproj: PruneTreeSitterGrammars now RID-aware (win builds strip .so/.dylib; linux builds strip .dll and keep their .so) — cross-platform releases stay ~13-21 MB instead of 590.
- `exe smoke` under Native AOT prints an honest refusal (reflection JSON needs dynamic code; `selftest` runs fully everywhere).
## v0.12.0 (2026-11-14)

- **`create` (#31, design review 2026-11-14)**: file birth INSIDE SmartEdit — `create(path, content?, create_parents?, attention?)` opens a phantom RAM session over a not-yet-existing path; **nothing touches disk until `save`** (shadow insurance included). The syntax gate finally attends the birth of code:
  - advisory parse of the seed right in the create response (`gate: new_errors` + `gateErrors[]` — instant feedback, non-blocking);
  - the FIRST save gates hard (empty baseline = every syntax error is NEW; fix in RAM, save once; `force=true` is the conscious override) — the design review kept the gate strict;
  - existing file or live session on the path → `already_exists` (create never truncates); file appearing between create and save → `create_conflict` (no clobber; force overwrites);
  - missing parent dirs → `parent_missing` with a hint, or `create_parents:true` (dirs created at save — disk-philosophy preserved); new files are UTF-8 no BOM; NUL bytes and >2MB seeds rejected; cross-process mutex covers phantom paths too.
  - Rejected in review: BASIC-style `open` modes (write/append bypass the gate and break RAM-staging), implicit auto-create in edits (garbage files from path typos), a separate append tool (`insert_after(totalLines)` exists).
- Fix: PieceTable with a zero-line base (create's empty phantom) no longer emits a phantom base piece (IndexOutOfRange in BasePieceSpan).
- `open` on a missing file now hints `create(path, content?)`.
- Tools: 26 → 27; help() covers create; smoke +6 checks (phantom/already_exists/broken-seed advisory + first-save block). **284 selftest checks ALL PASS, 67 smoke checks 0.9s**.
## v0.11.2 (2026-11-14)

- **Live smoke suite (#30)**: `SmartEdit.Mcp.exe smoke` spawns the real server over stdio JSON-RPC and pokes every tool (happy + edges) plus a **drunk-LLM pack** (wrong line math caught by expect_old, ancient revs auto-recover, hallucinated session ids, garbage-typed args, 50K-char edits, emoji regexes, double-edits, dirty-file protection). Report names every failing check with expected/got; exit 0/1. **61 checks, 0.9s**. Wired into CI: build-test job + release job (runs on the PUBLISHED binary).
- **CI zip fixed**: the release asset packed only the exe — without the tree-sitter grammar dlls the syntax gate silently degraded (off_no_grammar) for every installed user. Zip now includes `tree-sitter*.dll`.
- Smoke-engine findings on the way: unread child stderr pipe deadlocks the server at 4KB (drained now); `initialize`/`tools/list` are plain-object results (checks use raw responses).
## v0.11.1 (2026-11-14)

- **#29 CRITICAL fixed — root cause, not a band-aid**: an insert piece can reference a SLICE of its buffer (any later edit inside a previously inserted block splits the piece: head/tail pieces carry FirstLine>0). Two read paths ignored that:
  - `GetLineText` read `SpanOf(buffer, inPiece)` without `p.FirstLine` → after a split, view/anchors/locator saw WRONG buffer lines (the "show displays text not in the file" anomaly, and the interleaved view);
  - `StreamContent`/`ContentLength` dumped the WHOLE buffer per piece → save wrote duplicated content to disk (the 369-vs-322 incident).
  Fix: piece-aware spans everywhere (`FirstLine + inPiece` for reads; `InsertPieceSpan` slice for stream/length) — the invariant "every read path sees the same logical document" now holds by construction. Repro'd by a minimal dump (piece `FirstLine=4` returning buffer lines 0-1), locked by 7 selftest checks (view per-line, disk == view CHARACTER-EXACT after replace_all inside an insert, BytesWritten/ContentLength == real file size, re-open identity) — **266 checks ALL PASS**.
- Added `PiecesDebug` diagnostic accessor.

## v0.11.0 (2026-11-13)

- **Attention tracking (#5)**: `open(path, attention:true)` — opt-in. The server tracks which line ranges the editor has actually SEEN (`show` ranges, `find` snippets/spans, `goto` symbol lines); a mutation touching an unseen range carries a non-blocking `blind` warning ("lines 4..4 not seen — nearest seen: 1..2 via show (r0); show them first"). `edit_batch` names the first unseen op (`edits[1]: …`). Guards confident wrong-line edits that neither rev nor `expect_old` catch when the anchor is skipped. Seen-intervals merge per actor; cleared on external reset.
- **Parameterized edit recipes (#8)**: `recipe_save(name, steps[{find,replace}], description?)` persists a refactor shape with `{{param}}` placeholders; `recipe_apply(name, params, paths[1..16], dry_run?, save?)` replays it by TEXT anchors — every anchor located in every file BEFORE anything applies; any divergence (`not_found`/`ambiguous`) → `recipe_diverged` naming file+step, nothing applied. Atomic per file (edit_batch), RAM-staging by default (save per file, or `save:true` best-effort — the syntax gate reports honestly per file). `recipe_list()` shows what exists. Recipes live in the data dir as JSON (name `[a-z0-9._-]{1,64}`).
- Tools: 23 → 26 (`recipe_save`, `recipe_list`, `recipe_apply`); help() covers both features; `blind` field on mutation/batch results (null unless opted in).
- Selftest: +11 (attention off-by-default / blind / seen-silences / interval cover / batch names edits[i]; recipe save/collect/locate/apply/diverge 0 and ambiguous) — **259 checks ALL PASS**.

## v0.10.0 (2026-11-13)

- **Built-in tree-sitter syntax gate (#28, design review 2026-11-13)**: `save` on `.cs .js .ts .tsx .py .sh` is blocked with `syntax_gate` if the edit introduced **NEW** syntax errors vs baseline — the number-one real-world failure class (agent breaks code, saves, walks away). Design per the review verdict:
  - **Fingerprint-matched baseline, not coordinates**: pre-existing errors never block; a shifted/moved error is not "new". Baseline = text at open (lazily, on first gated save), refreshed to the saved text after every successful save; `check` never touches it; external-change reset rebuilds it.
  - **`missing` diagnostics name the absent token** (`;`, `)`, `fi`) — 1-based row/col, `gateErrors[]` in every save result (`gate: pass|forced|off|degraded|skipped_too_large|off_disabled|off_no_grammar`).
  - **Degradation is explicit, never silent**: parse budget 1.5 s; timeout/crash → `syntax_gate_degraded` block with the `force` escape hatch (a silent pass would be a hole — review verdict); 3 consecutive strikes auto-disable that language's gate until restart.
  - **Engine**: [TreeSitter.DotNet](https://www.nuget.org/packages/TreeSitter.DotNet) (MIT), grammars load lazily per language (~ms; first gated save pays once). Signal = collected ERROR/MISSING nodes; root `HasError` is ignored — the C# grammar flags phantom error-states on valid collection-initializer constructs (corpus finding). No plugins, no Node, no Roslyn; nothing is downloaded at runtime.
  - **Honest limits**: Python indentation errors slip through (grammar-tolerant); HTML not gated (lenient by nature); cascade errors (fixing a brace "uncovers" older ones) may block — `force` is the documented escape.
- **Distribution**: publish pruned from ~590 MB of all-platform grammars to win-x64 + 7 grammars ≈ **13 MB** (exe + `tree-sitter*.dll` set). The library is a NuGet dependency — nothing vendored into the repo.
- Selftest: +12 gate checks (clean pass, block, force-publish, baseline absorb, line-shift non-flake, `check` doesn't eat baseline, `.txt` off, js/bash gated, python limit documented) — **248 checks ALL PASS** (also green from the published binary).

## v0.9.3 (2026-11-13)

- **`unsaved` nag in every response** (review round 2 — the top-ranked field pain): the agent edits, forgets `save`, runs tests via bash → tests see the OLD disk code → debug spiral. Now every edit/show response on a dirty document carries `unsaved: true` (transactions report `unsavedFiles: N`) — the nag rides along until you save
- **`replace_content` scope bounds** (review note): optional `start_line`/`end_line` narrow the uniqueness scope — the boilerplate antidote (don't extend the snippet, bound it); `ambiguous_match` now suggests the bounds
- **`server_version` in every error payload** (review verdict): a legacy binary in the field is visible in the error itself — the v0.7.2 stale-save class becomes operationally diagnosable
- **Path-mode peers_dirty bug (found by our own new test)**: a fresh path-document got an `s:`-attachment instead of `p:`, so the SECOND path call created a duplicate attachment and `save` saw its own edits as peers. New documents now open with the reusable `p:` id from the start
- Selftests: +6 (nag chain, scope bounds, unsavedFiles, server_version in payload) — 237 total, ALL PASS

## v0.9.2 (2026-11-13)

- **Cross-process coordination (#26, design review)**: two SmartEdit instances on the same file used to fight silently — the second's save hit an opaque EBUSY (or worse, clobbered). Now every document holds a named mutex on its canonical path for its lifetime; the second process gets an explicit `cross_process_lock` error at first touch, pointing to the shared journal for pids. Crashed owner → mutex auto-recovered (AbandonedMutexException handled)
- **Corpus fuzz of the lexer** (review verdict): the selftest now scans ALL ~39 .cs files of this repo (fixtures inside strings included) and requires ZERO false bracket diagnostics — the "boy who cried wolf" reflex from the field report is now a locked regression, not weather
- Selftests: +3 (cross-process lock/open-after-release, corpus) — 231 total, ALL PASS

## v0.9.1 (2026-11-13)

- **`replace_content` — edit by exact text, no line numbers** (external dogfooding report: "~6 line-math errors in one session; the winning combo is find→show→replace WITH an anchor" — this removes the line math entirely). Replaces an exact snippet (multiline; partial-line matches keep the surrounding text); must occur EXACTLY once: 0 → `not_found`, >1 → `ambiguous_match` listing the matching lines. Applies through the same anchored pipeline (expect_old + diagnostics). 23 tools
- **`disk_conflict` hint no longer invites destruction**: was "pass force=true to overwrite anyway" — agents obediently forced and clobbered external fixes (a real incident in the report: a stale session reverted a fix). Now: "SHOW the range and RE-APPLY on top; force=true DISCARDS the on-disk version (destructive)" — in the error, the save tool description and the help page
- Also from the report, verified: `edit_batch` with empty `new_text` (range deletion) works on current — not reproducible; the bracket false-positives were the v0.9 lexer bug (fixed here)
- Selftests: +6 (unique / ambiguous / not-found / multiline-partial / empty-replace / empty-find) — 228 total, ALL PASS

## v0.9.0 (2026-11-12)

- **path-first API — the `open` ritual is dead**: EVERY session tool now accepts `path` directly (`show(path, ...)`, `replace_lines(path, ...)`, `save(path)`, even `close(path)`); the server attaches you to the shared document on first use and reuses it on every subsequent call. `open` remains for its unique payload (code_outline preview, note, encoding) but is never a prerequisite. Passing both `session_id` and `path` → `ambiguous_target`. Schemas updated honestly: `session_id` is no longer in any `required` array
- **`expected_rev` is now optional everywhere**: omit it and the server anchors to the last rev YOU observed through that attachment (reads deliver state, mutations advance it — the same feed-cursor semantics the collab events already used). Pin it explicitly when you want to assert no peer raced you. Path-mode now works with zero preamble: `show(path) → replace_lines(path, ...) → save(path)`, no rev bookkeeping at all
- **(#3) `edit_transaction` — multi-file all-or-nothing**: `steps=[{path|session_id, edits[], expected_rev?}]`. Two-phase under a global txn lock + per-file locks in canonical path order: phase 1 dry-validates EVERY range/anchor/rev on EVERY file, phase 2 applies. One bad step → `transaction_aborted` naming the file, NOTHING applied. Disk philosophy preserved: `save` defaults to false (RAM-staging — inspect diffs/diagnostics, then save); `save:true` saves per-file best-effort with honest `savedOk/saveError` per file (cross-file DISK atomicity is impossible on POSIX and not promised; RAM atomicity is). Guards: 1..16 files, ≤200 edits total, >8 files requires `reason`, duplicate file in steps → merge hint
- **Lexer fix (found by dogfooding)**: a `//` line comment used to carry its state into the NEXT line and blank it entirely — bracket diagnostics silently ignored the line after any comment (invisible until a comment landed right before `return Json(new Result {`). Line comments now end at EOL; locked by a regression check
- Selftests: +9 (path-mode chain, transaction atomicity/save/limits, lexer regression) — 222 total, ALL PASS

## v0.8.2 (2026-11-12)

- **unlock-when-clean (#14)**: a CLEAN session no longer holds its file handle between tool calls — git, formatters and scripts can write freely (regression: a v0.8.1 release commit went out incomplete because an idle clean session locked `MetaTools.cs` and the surrounding pipeline continued). The invariant is now ironclad: **DIRTY ⇒ the file is held (piece-table base protection); clean ⇒ the handle exists only for the duration of a tool call** (acquire/revive in `ToolOps.LockedAsync`, release in `finally`). Transparent to the agent: an external change while released → the next call silently starts fresh (rev=0, history cleared — old revisions belong to the replaced file); file deleted/moved → `disk_conflict` with a retry hint, never an NRE. Selftested: clean-with-live-attachment writable, dirty held, save releases, external replace resets, deletion → disk_conflict
- Skill/docs updated: the "close before external writes" ritual is GONE for clean sessions (it was papering over this bug)

## v0.8.1 (2026-11-12) (2026-11-12)

- **`help` tool — self-documenting API** (review verdict: "the cheapest token win — one call instead of 5 rounds of reverse-engineering"): one compact page with the tool map, `[start..end]` semantics, the rev protocol, and every error kind → exact next action. Plus a one-time invitation: `initialize` instructions point to it, and the FIRST tools/call of a process gets a second content block with the tip (never again in that session)
- **(#1) Structured retry + unified error envelope**: every error payload now echoes `session_id` and carries machine-actionable `retry: {strategy: reissue_with_rev|reanchor|reread_range, start?, end?}` alongside the prose hint
- **(#2) `code_outline` honesty**: open responses add `code_outline_total` + `code_outline_truncated` — the agent always knows whether it saw the whole file or just the top-50
- **(#3) `find` span**: each hit with a snippet carries `span: {start, end}` — edit that range directly, no follow-up `show` round-trip
- Selftests: 4 help checks + 3 polish checks; ~208 total, ALL PASS

## v0.8.0 (2026-11-11)

- **Universal literal lexer** (review-designed): ONE core + per-language profiles — C# raw `"""`/`$$"""`, Python triple/f-strings, JS template literals with nested `${}`, Java text blocks, C++ `R"delim(...)delim"`. Brackets stop lying about string contents; interpolation-hole code keeps its real braces (context stack for nested forms)
- **Structured `diagnostics` in every edit response**: `[{line, code, message}]` with machine codes (`bracket_mismatch`, `never_closed`, `stray_closer`, `unterminated_literal/comment/hole`); unterminated literals anchor at the OPENING line
- **`retry_on_stale` defaults to true** — provably-safe stale-rev recovery without asking

## v0.7.3 (2026-11-11)

- **Telemetry hygiene** (#10): `selftest` runs redirect their data dir (journal, declined-marker, downloads) to a temp folder — the shared production `mcp.log` now reflects real agent usage only (today's raw stats were poisoned by ~40 test runs: 6.1 % apparent errors vs 3.7 % real)
- **Empty-file insert** (#11): `replace_lines` with `start=1, end=0` on a 0-line file now inserts the first lines (same `end=start-1` convention as `edit_batch`) — previously the natural call was rejected with `invalid_range`
- **Session GC** (#12): `open` opportunistically detaches stale (>30 min silent) attachments with no pending edits (journaled per eviction); the shared document is kept — week-long servers stop accumulating abandoned attachments (16 leaked today)
- **Flavor-preserving updates** (#13): the updater detects its own install flavor — `fd` (framework-dependent) / `sc` (self-contained) / `aot` — and only offers a matching asset: an SC install can no longer miss updates or be downgraded to a runtime-dependent binary; when the AOT asset ships, AOT updates AOT→AOT
 
## v0.7.2 (2026-11-11)

- **save-torture guard**: two real-world incidents today showed `save` publishing the PREVIOUS rev's content (duplicate lines on disk while the in-memory document was correct). A deterministic (seeded) torture test now runs a shuffled stream of replace/batch/insert/delete/undo mutations with a save + byte-exact disk↔document comparison after EVERY step — 23 mutations / 29 saves, all byte-identical. The current engine is clean; the artifacts traced back to a legacy server binary still running from before the v0.7 rework. The guard locks the property forever

## v0.7.1 (2026-11-11)

- **Bracket check anchors**: `check` reports now anchor to the OPENING bracket's line (stack-of-pairs with positions, the canonical linter approach): a mismatched closer says `line 5: '}' here, but '(' from line 4 is still open — missing ')'?'`, an unclosed opener says `line 1: '{' opened here is never closed (missing '}')` — at its own opening line, outermost first, with the missing closer named. A mismatch now resyncs the stack (one error no longer cascades through the rest of the file); a stray closer says `closes nothing`. Selftested (mismatch anchor, own-line report, source order, stray closer)
- **Fixed**: `insert_after` diff context showed the line ABOVE the anchor and hid the anchor line itself (`Context(line-2,2)` off-by-one — the diff displayed an irrelevant older line); now the line you insert after is always in the context. Selftested

## v0.7.0 (2026-11-11)

- **`retry_on_stale`** (#1, P0 per telemetry — stale_rev was 8.6 % of replaces / 64 % of all errors): `replace_lines` and `edit_batch` accept `retry_on_stale: true` — on `stale_rev` they auto-retry **once**, and only when it is provably safe: the `expect_old` anchor still matches at the fresh rev, or the range was untouched by the intervening edits (line shifts are tracked through structured spans now recorded in the mutation history; the apply lands at the *shifted* coordinates). The response carries `recovered: true` + `intervening: ["r5 s876b8ca7: insert_after 9 (+1 lines)", …]` — what others did meanwhile. **Never a blind retry**: a semantically changed range returns a structured `stale_conflict` with the current text of the range in `current_text` ("both versions" without a separate `show`) and a `retry_hint`. Error payloads gained `retry_hint`/`current_text` fields. Undo/replace_all/unknown spans are conservatively unsafe. Without the flag the behavior is unchanged. Selftested: anchor intact, untouched range, hijacked range (conflict), top-insert shift math, whole-batch recovery, flag-off pass-through
- AOT experiment fix: `-p:SelfContained=true` added (NETSDK1102 — AOT requires self-contained even though the csproj Release profile pins framework-dependent)

## v0.6.3 (2026-11-11)

- **Self-contained asset** (#7): every release now ships `SmartEdit-sc-win-x64-vX.Y.Z.zip` (~85 MB single exe, no .NET runtime needed) alongside the framework-dependent one. `install.ps1` picks it automatically when no .NET 10 runtime is present — no more hard failure on runtime-less machines. The SC binary runs the full selftest gate in CI before release
- **AOT experiment** (#7): CI gains a non-blocking `aot-experiment` job (tag builds) that compiles Native AOT on the runner's MSVC linker and runs selftest — result feeds the decision to ship an AOT asset

## v0.6.2 (2026-11-11)

- **Code outline in the `open` response** (#2): opening a code file (C#, Python, JS/TS, Java, C/C++, markup) of ≤5000 lines now returns `code_outline` — the top 50 symbols (kind/name/line) — and warms the symbols cache (recomputed only on rev change). Kills the separate exploratory `symbols` call that telemetry showed agents skipping (3 uses / 86 opens). Non-code and oversized files omit the field. Selftested (symbols present, non-code null, >5k gate)
- **CI** (#6): GitHub Actions workflow — every push/PR runs `dotnet build -c Release` + the full `selftest` gate; a `v*` tag additionally publishes the win-x64 zip and attaches it to a **draft release** (a human publishes after review). Release builds are no longer hand-rolled

## v0.6.1 (2026-11-11)

- **Auto-install**: OK in the update dialog now *installs* the update — no user action beyond the click. The zip is downloaded to a temp dir, extracted, and the running binary replaces itself: Windows uses the rename dance (a running exe can't be overwritten but can be *renamed* → current file becomes `.exe.old`, the new exe takes its place, `.old` is cleaned up on the next start; rollback if the swap fails), Linux atomically overwrites its own binary. The new version takes effect on the next server start (a live process can't hot-swap). On failure the zip path is logged for a manual update. Dialog text now says "Install". Selftested (`ReplaceBinary` dance on temp files)

## v0.6.0 (2026-11-11)

- **Update check**: on startup the server fetches the GitHub latest release (background thread, 5 s timeout — stdio is never blocked). A newer version triggers a native system dialog with the release notes and OK/Cancel: **OK** downloads the release zip to `<DataRoot>\downloads` and opens the folder; **Cancel** is remembered per-version — a declined version is never offered again, the next release will ask. Windows: `MessageBoxW`; Linux: `zenity`/`kdialog`/`xmessage` under DISPLAY/WAYLAND_DISPLAY, headless → journal notice only. Kill switch: `--no-update` arg or `SMARTEDIT_NO_UPDATE_CHECK=1`. Selftested (version compare, decline memory, dialog text, kill switch); the full popup→download flow was verified live

## v0.5.3 (2026-11-11)

- **Security**: `SMARTEDIT_LOG=debug` no longer writes raw JSON-RPC lines into the shared journal — tool-call arguments (file contents, edit texts, notes — potentially logins/tokens) were landing in the machine-wide `mcp.log`, readable via the `log` tool from any chat/project. Debug lines now carry method/id/length only (`← id=7 method=tools/call len=15234`); payloads never enter the journal. Selftested (`debug-brief …`)

## v0.5.2 (2026-11-11)

- **Security**: log injection (log forging) fixed — `Log.Write` now escapes `\r`/`\n`/`\t`, ANSI ESC and other control chars (plus U+2028/2029) in every message; one journal entry is exactly one line. Client-controlled data reaches the journal via tool names, `path` file-name parts (`Path.GetFileName` does not strip `\n`), `session_id`s, and exception texts — a raw newline there could forge entries that the `log` tool later shows to agents in *other* chats/projects (the journal is machine-wide shared). Covered by a selftest (`log: sanitize … log forging impossible`); unhandled-exception logging switched from `{ex}` (multi-line stack) to `ex.Message`
- **`SMARTEDIT_TELEMETRY=off`** (also `0`/`false`): opt-out of telemetry — the `tool … → ok` lines with args summary. Error lines stay (diagnostics, not telemetry)

## v0.5.1 (2026-11-11)

- **Fixed**: UTF-8 detection falsely rejected valid files when a multi-byte (e.g. Cyrillic) character started exactly at the 4096-byte sample boundary — `open` and post-save reload failed with a wrong "not valid UTF-8". Detection now uses an exception-free prefix scanner (boundary truncation allowed, broken continuation inside = honest NotUtf8). Regression-tested.

## v0.5.0 (2026-11-11)

- **`undo(n)`** — undo as a *compensating mutation*: new rev, inverse ops recorded in history (so `undo` after `undo` naturally redoes); locations re-found by content, peers' unrelated edits don't block; `undo_conflict` when the text is gone or ambiguous (nothing applied, all problems listed); edits over 200 lines per side are not invertible (`nothing_to_undo`)
- **`goto(name)`** — find symbols by name substring with exact line numbers
- **`log(tail/grep/level/errors_only)`** — the shared journal of ALL server processes (every tool call, error+kind, per-pid) exposed to the agent itself as an emergency handle; interprocess mutex, rotation at 5 MB (`mcp.log.1/.2`)
- Telemetry v2: millisecond timings, args summary (session, file, counters, feature flags `expect_old`/`dry_run`/`note`/`force`) in the journal
- Structure: collaboration model extracted to `Sessions.cs`; undo/goto in `NavTools.cs`
- Reviewed externally (parallel second opinions): undo ranked P1 by both; macros rejected ("the model IS the macro executor"), background timers rejected for a no-push stdio server

## v0.4.0 (2026-11-11)

- **Multi-agent collaboration**: one shared document per file path, N attachments (`open` reuses the document, `reused:true`); single piece table and rev space for all editors
- **Named offenders**: `stale_rev` errors say who changed what and when — `(r17 by s3: replace 41..52 @ 12:33)`
- **Presence**: `open(path, note)` lists peers (id, note, pending edits, stale marker) + recent edits; `show`/`find` append missed `events` only when the caller fell behind (zero token tax otherwise); `sync(since_rev)` for explicit resync
- **`peers_dirty` save guard**: save refuses while other sessions have unsaved edits; `force=true` publishes everything (one document = one truth)
- `close` = detach (document lives while peers are attached); liveness via last-seen + 30-min stale marker
- Architecture externally reviewed: 6/10 as proposed, 8/10 after revisions

## v0.3.1 (2026-11-11)

- **`sessions`** tool — diagnostics: every open document and attachment (the mmap lock makes forgotten sessions visible)
- **`close(discard=true)` keeps the shadow snapshot** on disk (path returned in the response) — unsaved work recoverable by copying over the file; previously discard deleted it irrecoverably

## v0.3.0 (2026-11-11)

- **`edit_batch`** — atomic multi-edit in one call: all ranges and `expect_old` anchors validated BEFORE anything applies (one bad edit rejects the batch, all mismatches reported at once); applied bottom-up so line numbers need no shift math; `end = start-1` inserts; single rev bump
- **`replace_all`** — literal (non-regex) whole-file replace; refuses entirely above `max_lines` (partial rename breaks code)
- **`expect_old`** anchors on `replace_lines` — content verification against the agent's own line math (`anchor_mismatch` names the line)
- **Structured errors**: tool errors are JSON `{"kind","message","current_rev","total_lines"}` — kinds: `stale_rev | anchor_mismatch | invalid_range | invalid_args | unknown_session | disk_conflict | dirty_close | too_large | bad_regex | batch_overlap`
- `save` no longer bumps rev (save does not renumber lines)
- `check` streams (full-file audit up to 200k lines, RAM flat); `tree(recent_hours=N)` lists recently modified files
- CodeStrip: interpolation-aware `$"…"` stripping (holes are code, `{{ }}` escaped) — removed the whole-line skip that broke multi-line calls
- JSON-RPC: malformed input gets a spec-compliant `-32700` response with `id:null`

## v0.2.0 (2026-11-11)

- Structure vision: **`symbols`** (C#, Python, JS/TS, Java, C/C++, XML/HTML — line numbers match show/replace), `find(context=N)` snippets + symbol breadcrumbs, **`check`** bracket audit, **`tree`** project map (C# namespace groups), `file_info`, `convert` (re-encode in place), `calc`
- `save` default encoding changed to **keep** (never mangle encodings implicitly)
- Shadow snapshots after each mutation (≤32 MB files); atomic save (temp+rename) with `.smartedit-bak` backup and mtime/size conflict detection

## v0.1.0 (2026-11-10)

- Core: `open/show/find/replace_lines/insert_after/save/close`; rev-based optimistic concurrency; mmap + piece table + parallel line index (1.2 s open / 0.6 s find / 1.5 s save on 300 MB); UTF-8 of any size, cp1251/UTF-16 via explicit encoding; selftest suite
