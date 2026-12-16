# ADR-<NNN>: <Application> uses the <workstation | server> garbage collector

Template for the GC-mode decision required by ENG-STD-PERF-001 MEM-016. Replace every `<placeholder>`, delete the guidance in italics, and keep the measured table.

- **Status:** proposed | accepted, <YYYY-MM-DD> (<who asked for it>; recorded here as MEM-016 requires)
- **Applies to:** `<project or assembly>` and <branches or sites built on it>
- **Setting:** `<ServerGarbageCollection>false|true</ServerGarbageCollection>` in `<project>.csproj`, which writes `"System.GC.Server": false|true` into the published `runtimeconfig.json`. No environment variable or `web.config` entry is needed, so it works on any host.

## Context

- **Host limit:** <host name> enforces <N> MB. Which counter the host applies (private bytes or working set) is <confirmed: ... | not confirmed, so both are tracked>.
- `Microsoft.NET.Sdk.Web` sets `ServerGarbageCollection` to **true** by default. The server collector keeps one heap and one gen0 budget per CPU core and commits them up front. On <machine, N cores> that was about <X> MB of GC memory committed and unused, with only about <Y> MB of live objects.
- A property with the wrong name is ignored silently: `ServerGarbageCollector` does nothing, `ServerGarbageCollection` is the one the SDK maps. Add a test that pins the right one (for example a `MemorySettingsTests` that reads the project file or the generated `runtimeconfig.json`).

## How to choose the GC mode

1. Find the constraint. A host memory cap, a container limit, or a small core count favors the workstation collector. A high-core machine with high request concurrency and no tight memory cap may favor the server collector.
2. Measure both, plus the candidate tuning knobs, on a Release build with the same workload (see "How to measure"). One run per row is a start; repeat the rows that decide the outcome.
3. Compare the numbers that the host actually enforces first (private bytes or working set), then speed.
4. Prefer the mode with defaults over a mode plus a knob, when the saving is similar. A knob is something to maintain.
5. Do not stack GC settings without measuring. Combinations can be worse than either setting alone.
6. Record the decision here and add the guard test.

## What was measured

Conditions: <Release build of branch X, environment, logging level, database, workload>. Each row: a fresh start, then <the pages walked>, then the process figures and `dotnet-counters` (System.Runtime). One run per row except where noted.

| Setting | Private bytes | Working set | GC committed |
|---|---|---|---|
| Control: server GC (the SDK default) | <MB> | <MB> | <MB> |
| Concurrent GC off | <MB> | <MB> | <MB> |
| Gen0 budget capped at <N> MB (`DOTNET_GCgen0MaxBudget`) | <MB> | <MB> | <MB> |
| Workstation GC | <MB> | <MB> | <MB> |
| Workstation GC and concurrent GC off | <MB> | <MB> | <MB> |
| Workstation GC and the gen0 cap | <MB> | <MB> | <MB> |
| Chosen setting, applied through the project property (no environment variables) | <MB> | <MB> | <MB> |

- After <N> more requests: control <MB> private and <MB> working set; chosen <MB> and <MB>.
- Speed: <N> sequential requests took <a> to <b> ms each for the control and for the chosen setting, in <k> runs each. <No difference measured | difference>.
- Interactions: <note any combination that was worse than its parts>.

### Measuring the effect

Record your own control and each variant in the table above. Run each configuration the same number of sequential requests, at least twice, and compare private bytes, working set and GC committed as well as request time. Test one setting at a time: stacked settings can be worse than either alone.

## Decision

<Use the workstation | server collector with its defaults (concurrent GC left on).> <One sentence on why: for example, it gives the saving of the best tuning knob without a knob to maintain.>

## Consequences

- <Measured saving: X MB less private memory and Y MB less working set after a normal session.>
- <Whether this alone fits the host cap, and what else the memory budget needs (see `MEMORY-BUDGET.md`).>
- Throughput under heavy parallel load is lower with a single heap. <Expected request rate>; if it grows, measure before returning to the server collector.
- To go back: remove the property (the Web SDK default returns), or set `<ServerGarbageCollection>true</ServerGarbageCollection>`.
- To check on a host: the deployed `<project>.runtimeconfig.json` must contain `"System.GC.Server": <false|true>`.

## How it was measured (to repeat)

`dotnet-counters collect --process-id <pid> --counters System.Runtime --format csv`:

- `dotnet.gc.last_collection.heap.size` (live heap, summed over generations)
- `dotnet.gc.last_collection.memory.committed_size`
- private bytes and working set from the process (`tools/measure.ps1` can record these)

Verify the metric names against your runtime version. Start the app from the project folder, so that anything that scans the current directory or the application folder (for example a plugin loader) does not load more assemblies than in production, which would inflate the numbers.
