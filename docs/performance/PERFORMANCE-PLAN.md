# Performance and memory plan (ENG-STD-PERF-001)

Template for a phased adoption of the standard. Replace every `<placeholder>`, delete phases or items that do not apply, and record real numbers as each phase completes.

Standard: `standards/ENG-STD-PERF-001-aspnet-performance-memory.md`
Written <YYYY-MM-DD> on `<branch>`. Owner: <name>.

## Findings (fill in during Phase 0)

| # | Finding | Rule | Evidence |
|---|---|---|---|
| 1 | <what is slow or wasteful> | <rule IDs, for example DATA-002, DATA-004> | <measurement or analyzer run> |

## Tools installed in the repository

| Tool | Use |
|---|---|
| `tools/measure.ps1` | Time page requests (cold and warm) |
| `tools/dbcost.ps1` | SQL statements, rows, and logical reads per request |
| `tools/static-files.ps1` | Bytes and server CPU per static file and encoding |
| `tools/scan.sh` | Run the analyzer scan on demand |
| `tools/summarize-analyzers.py` | Summarize analyzer output by rule and project |
| `performance.globalconfig` | Analyzer severities |

## Phase 0: baseline measurement

Goal: know the current numbers before changing anything (EVID-001, OBS-004).

- [ ] Choose the pages and endpoints that matter (most visited, slowest, heaviest data).
- [ ] Run `tools/measure.ps1` on each (1 cold request plus several warm ones). Record warm ms.
- [ ] Run `tools/dbcost.ps1` on each. Record SQL statements, rows read, and logical reads.
- [ ] Record process memory after a realistic page walk (see `MEMORY-BUDGET.md`).
- [ ] Run the analyzer scan once with `tools/scan.sh` and summarize it with `tools/summarize-analyzers.py`. Record the counts by rule, split into production projects and test projects.
- [ ] Record the environment (build configuration, database size, machine). Numbers from a Debug build show shape, not production speed.
- [ ] Write the baseline into the table below and store it in `docs/performance/`.

| Page / endpoint | Warm ms | SQL statements | Rows read | Logical reads |
|---|---|---|---|---|
| <page> | | | | |

## Phase 1: analyzers as warnings

Goal: see every violation in every build without breaking anyone.

- [ ] Add the analyzer packages and `BannedSymbols.txt` (standard section 6.1 and 6.3).
- [ ] Load `performance.globalconfig` with every rule as a **warning**.
- [ ] Decide whether test projects load it. If a glob section in the config does not take effect for test projects, exclude them by project name in the build props.
- [ ] Confirm each banned-symbol entry fires with a deliberate violation in a scratch file (standard section 6.3).
- [ ] Verify each diagnostic ID against the pinned analyzer versions (standard section 6.2).
- [ ] Record the warning count per rule (production and tests) as the starting backlog.

Exit: every build reports the violations as warnings, and the backlog is counted.

## Phase 2: fix

Goal: drive the backlog to zero, largest and cheapest first.

- [ ] Fix design-level findings first (N+1 queries, unbounded results, loading whole entities or collections for display, unbounded caches, undisposed resources, blocking calls). Measure before and after each with the Phase 0 tools.
- [ ] Apply automatic fixes where safe (`dotnet format analyzers`, with `--severity info` to include suggestions). Review the diff; revert rewrites that change behavior and are not on a hot path.
- [ ] Fix or suppress each remaining finding. A suppression carries a reason, and an ADR reference if it deviates from a MUST rule (standard section 8).
- [ ] Re-run `tools/scan.sh` and `tools/summarize-analyzers.py`. Track the count per rule until it is 0.
- [ ] Decide the memory and GC items (`ADR-workstation-gc.md`, `MEMORY-BUDGET.md`).
- [ ] Apply bounded output or data caching only after the underlying work is efficient (RB-001, standard section 4.3).
- [ ] For static assets, measure per-file bytes and CPU with `tools/static-files.ps1` before changing how they are compressed or served (WEB-001, WEB-002).

Exit: zero warnings in production projects (or each remaining one suppressed with a recorded reason).

## Phase 3: analyzers as errors

Goal: make the rules unbreakable.

- [ ] Change the rules in `performance.globalconfig` from `warning` to `error`, MUST-level rules first (standard section 6.2). Keep noisy rules as warnings only until their backlog is clean.
- [ ] Remove any list that keeps rules from failing the build (for example a `WarningsNotAsErrors` list) once its projects are clean.
- [ ] Optionally enable `TreatWarningsAsErrors` once the whole backlog is clean.
- [ ] Confirm a deliberate violation now fails the build.

Exit: a new violation fails the build.

## Phase 4: convention tests

Goal: guard what analyzers cannot see (standard section 7).

- [ ] A test that fails if a rule is not an error or a project relaxes one (reads the config and build props).
- [ ] Architecture tests: page models do not depend on EF Core (RAZOR-003), caching lives only in decorators (CACHE-005).
- [ ] Query-count assertions on key handlers (DATA-003, section 7.4).
- [ ] Row-count or read-count tests that fail when a list page's cost grows with the size of the data (DATA-004).
- [ ] Allocation tests on designated hot paths (EVID-002, section 7.2).
- [ ] A test that pins each memory or GC setting you changed (for example the exact property name for the GC mode).
- [ ] Mutation check: deliberately break the guarded behavior and confirm the intended test fails.
- [ ] Configuration tests for production-only rules (RAZOR-001, OBS-002).

Exit: each recorded decision has a test that fails if it is undone.

## Phase 5: ongoing

- [ ] Per-page performance budgets recorded in `docs/performance/` (OBS-004): ms, rows, logical reads, and bytes.
- [ ] Benchmarks and load tests for critical paths run in CI with regression thresholds (EVID-004).
- [ ] The pull request checklist (standard section 9) is part of the PR template.
- [ ] New findings are fixed or suppressed with a reason; new MAY-level optimizations carry before/after evidence (EVID-001).
- [ ] Review the standard and this plan annually and on each major .NET release (standard section 10). Re-measure GC and memory decisions at the same time.
- [ ] Re-check any High-Performance Profile component at its ADR review date (HP-706).

## Risks and decisions needed

- <Decision that depends on external information, for example whether the database edition supports full-text search>.
- <Decision that depends on how a feature works, for example view counting versus output caching>.

## Already good

<List the practices the application already follows, so they are protected by tests rather than rediscovered.>
