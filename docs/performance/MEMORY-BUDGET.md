# Memory budget: staying inside <N> MB

Template. Replace every `<placeholder>`. Related: `ADR-workstation-gc.md` (the GC decision, ENG-STD-PERF-001 MEM-016) and `tools/measure.ps1` (the measuring script).

## Goal and host cap

- **Target:** run in <N> MB (stated <YYYY-MM-DD> by <who>).
- **Host:** <host name> enforces <N> MB. **It applies <private bytes | working set>** (<confirmed by whom, date | not confirmed, so both are tracked>). The column of the table below for that counter is the number that matters, but both columns are still measured.
- **In production:** <where a running site shows its own numbers, for example a system-information page showing private bytes against the cap, the working set, and the managed heap>.

## How to budget memory under a host cap

1. **Find which counter the host enforces.** Private bytes and working set differ a lot (shared and mapped code count in the working set). Ask the host, or test. Budget against the enforced counter.
2. **Measure a baseline** on a Release build, with a realistic workload, nothing else running: idle (public requests only) and after the heaviest realistic walk (for example the admin or reporting pages). Memory usually does not come back when the site is idle, and the first heavy page costs the most (loaded assemblies); later pages add a few MB each.
3. **Take the cheapest wins first**, in this order, re-measuring after each:
   - GC mode (workstation instead of the Web SDK's server default): see `ADR-workstation-gc.md`.
   - Bounded work for memory-hungry features (image processing, report generation): set explicit memory limits, thread counts, and decode sizes.
   - Avoid loading large native or managed libraries on pages that do not need them (for example replace a runtime query for a fixed list with a constant list, guarded by a test that compares the list with the library after package updates).
   - Load only the assemblies you need (plugin or extension scanners should load only your own assemblies, not every DLL in the folder).
   - Bound every cache (CACHE-001): set a size limit or expiration.
4. **Check ideas against measurement before adopting them.** Record the ones that did not help so they are not retried.
5. **Guard each gain with a test** where possible, so a later change cannot silently undo it.
6. **Verify on the real host.** Local numbers show shape; the host's own counter decides.

## What to measure and how

- **Process figures:** private bytes and working set, via `tools/measure.ps1` or the process list.
- **Runtime figures:** `dotnet-counters collect --process-id <pid> --counters System.Runtime --format csv`, looking at the live heap size, the GC committed size, and loaded assemblies. Verify metric names for your runtime version.
- **Procedure:** fresh start, then the page walk you chose, then read the figures. Repeat after N more requests to see growth. One run per row is a start; repeat rows that decide something.
- **Start the app from its project folder** so that scanners of the current or application folder behave as in production.
- **Heap profile:** `dotnet-gcdump collect -p <pid>` splits the GC heap from mapped code. Use it when the counters do not explain the numbers (see RB-003 in ENG-STD-PERF-001).

## Baseline (<YYYY-MM-DD>)

<Branch>, Release build, <environment>, <database>, nothing else running.

| State | Working set | Private bytes |
|---|---|---|
| Idle, public requests only | <MB> | <MB> |
| After <the heavy page walk> (SDK default GC) | <MB> | <MB> |
| <Other deployment variant, if relevant> | <MB> | <MB> |

## What was done

| Change | Effect (measured) | Guard |
|---|---|---|
| <GC mode change> | <before to after, private and working set; request speed> | <test name> |
| <Memory limit on a hungry feature> | <peak before to after; time> | <where the limit is applied> |
| <Avoided a library load> | <what no longer loads> | <test> |
| <Narrowed assembly scan> | <modules and working set before to after> | <test> |

## Measured and not worth doing

Record each rejected idea with its numbers, so it is not retried:

- <Idea>: <measured result, why rejected>.
- <Idea>: <measured result, why rejected>.

### Things worth measuring

- Baseline after the first few heavy pages with the default GC, then with the workstation GC: working set and private bytes (the host may enforce only one of them).
- The first heavy page after startup, when assemblies load; later pages usually add a few MB each.
- Image or document libraries: set a memory limit, an area limit and a thread limit, and compare peak private memory.
- Assembly scanners (plugin or extension finders): restrict them to your own assemblies.
- Anything you try and reject (ReadyToRun, EF compiled models, extra GC knobs): record it with the numbers so it is not retried.

## Still open

- [ ] Which counter the host enforces: <answer, date>
- [ ] Verify on the real host: <what is needed>
- [ ] A heap profile (`dotnet-gcdump`) to split GC heap from mapped code
- [ ] <Other>
