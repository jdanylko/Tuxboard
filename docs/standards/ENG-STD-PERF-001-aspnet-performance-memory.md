# ASP.NET Core Performance and Memory Engineering Standard

| | |
|---|---|
| **Document ID** | ENG-STD-PERF-001 |
| **Version** | 1.2 (generic edition) |
| **Date** | 2026-12-15 |
| **Applies to** | ASP.NET Core Razor Pages applications written in C# on .NET 9 or later |
| **Owner** | _(assign)_ |
| **Review cadence** | Annually, and on each major .NET release |

---

## 1. Purpose and scope

This standard defines the performance and memory practices that ASP.NET Core Razor Pages applications must or should follow. Its goals are:

1. Prevent the most common, most expensive performance defects before they reach production.
2. Keep optimization work evidence-based, so complexity is only introduced where a measurement justifies it.
3. Keep rules **verifiable**. Wherever possible, a rule is enforced by an analyzer, a banned-API entry, or an automated test rather than by memory and goodwill.

The standard applies equally in spirit to MVC controllers, minimal APIs, and background services hosted in the same solution. Where a rule is specific to Razor rendering, it says so.

### 1.1 Relationship to SOLID

Optimizations must not erode the design. In particular:

- Cross-cutting optimizations such as caching are applied as **decorators** or middleware, never embedded in page models (SRP, OCP).
- Low-level, allocation-sensitive code lives in small, focused components behind interfaces so callers stay clean and testable (DIP, ISP).
- Optimized components carry their own benchmarks and tests (see Section 7).

### 1.2 Baseline and High-Performance Profile

Sections 4.1 to 4.9 form the **baseline**, which applies to every project. Section 4.10 defines an **opt-in High-Performance Profile** for individual components with extreme throughput or latency targets. It covers SIMD, unsafe and low-level memory code, low-level concurrency, direct pipe I/O, advanced runtime and GC tuning, and data-tier and serialization shortcuts.

A component adopts the profile only through the admission process in HP-001 to HP-007. Everything else in the application stays on the baseline.

---

## 2. Normative language and document types

### 2.1 Requirement levels

The key words below are used as described in RFC 2119.

| Level | Meaning | Deviation |
|---|---|---|
| **MUST / MUST NOT** | Mandatory. Violations fail the build or block the pull request. | Only via an approved exception (Section 8). |
| **SHOULD / SHOULD NOT** | Expected default. Valid reasons to deviate may exist. | "Comply or explain": the deviation is noted in the PR, and an ADR is required if it affects shared code. |
| **MAY** | Permitted optimization, applied only with evidence. | Not applicable. Evidence requirement is EVID-001. |

### 2.2 Document types

| Type | Purpose | Where |
|---|---|---|
| **Rule** | Mandatory, binary, verifiable. | Section 4 (levels MUST / MUST NOT) |
| **Guideline** | Context-dependent recommendation. | Section 4 (levels SHOULD / MAY) |
| **Instruction (runbook)** | Step-by-step procedure for a task. | Section 5 |
| **Profile** | Opt-in rule set applied to named components after approval. | Section 4.10 |

### 2.3 Enforcement codes

Used in the **Enforcement** column of every rule table.

| Code | Mechanism |
|---|---|
| **A:** _ID_ | Roslyn analyzer diagnostic (configured in `.editorconfig`) |
| **B** | Banned API (`BannedSymbols.txt`, diagnostic `RS0030`) |
| **T** | Automated test (unit, architecture, allocation, or integration) |
| **C** | CI gate (benchmark or load-test regression threshold) |
| **R** | Code review (checklist in Section 9) |

---

## 3. Rule ID scheme

`<DOMAIN>-<NNN>`, for example `ASYNC-001`. IDs are never reused. A withdrawn rule is marked **Withdrawn** in place.

| Domain | Area |
|---|---|
| DATA | Data access (EF Core) |
| ASYNC | Asynchronous programming |
| CACHE | Caching |
| RAZOR | Razor rendering and page models |
| WEB | Static assets, transport, and middleware pipeline |
| IO | HTTP clients, serialization, and streaming |
| MEM | Memory management and allocation |
| OBS | Logging and observability |
| EVID | Evidence and governance |
| HP | High-Performance Profile (opt-in, Section 4.10). IDs are grouped by hundreds: 0xx admission, 1xx CPU, 2xx unsafe, 3xx concurrency, 4xx server, 5xx runtime and GC, 6xx data and serialization, 7xx scale-out and measurement |

---

## 4. Rule catalogue

### 4.1 Data access (DATA)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| DATA-001 | SHOULD | Read-only queries use `AsNoTracking()` (or the context defaults to `QueryTrackingBehavior.NoTracking` and tracking is opt-in). | Avoids change-tracker allocations and snapshot cost. | R |
| DATA-002 | SHOULD | Queries project into DTOs or view models with `Select` instead of materializing whole entities for display. | Reduces rows, columns, and objects materialized. | R |
| DATA-003 | MUST NOT | Execute queries inside loops (N+1). Use `Include`, projection, or a single batched query. | N+1 is the most common cause of slow pages, and cost scales with data size. | T (query-count assertions, see 7.4), R |
| DATA-004 | MUST NOT | Return unbounded result sets from user-facing handlers. Apply paging or an explicit maximum. | Unbounded results cause memory spikes, LOH allocations, and slow responses. | T, R |
| DATA-005 | SHOULD | Use keyset pagination instead of `Skip`/`Take` on large tables or deep pages. | Offset cost grows linearly with page depth. | R |
| DATA-006 | SHOULD | Use `AsSplitQuery()` when including multiple collection navigations. | Prevents cartesian explosion in a single query. | R |
| DATA-007 | SHOULD | Register contexts with `AddDbContextPool`. Pooled contexts MUST NOT hold per-request state. | Reduces context construction cost. Per-request state in a pooled context leaks between requests. | R |
| DATA-008 | SHOULD | Use `ExecuteUpdateAsync` / `ExecuteDeleteAsync` for set-based changes instead of load-modify-save. | Avoids loading and tracking entities just to change them. | R |
| DATA-009 | MAY | Use compiled queries (`EF.CompileAsyncQuery`) on proven hot paths. | EF's query cache already covers most cases. Benefits are marginal elsewhere. | R (EVID-001) |

### 4.2 Asynchronous programming (ASYNC)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| ASYNC-001 | MUST NOT | Block on asynchronous work with `.Result`, `.Wait()`, `.WaitAll()`, or `.GetAwaiter().GetResult()`. | Causes thread-pool starvation under load. | A: VSTHRD002, B |
| ASYNC-002 | MUST | Handlers and services accept a `CancellationToken` and forward it to all downstream async calls (EF Core, `HttpClient`, streams). | Abandoned requests otherwise keep consuming database and CPU resources. | A: CA2016 |
| ASYNC-003 | MUST NOT | Use `async void`, except for event handlers where the signature requires it. | Exceptions are unobservable and can crash the process. | A: VSTHRD100 |
| ASYNC-004 | SHOULD NOT | Wrap synchronous work in `Task.Run` inside a request path to make it "async". | Moves work to another thread-pool thread with no throughput benefit and adds scheduling overhead. | R |
| ASYNC-005 | SHOULD | Return the `Task` directly (no `async`/`await`) when a method is a pure pass-through. Keep `async`/`await` when there is a `using` scope or `try`/`catch` around the call. | Avoids a state machine allocation. | R |
| ASYNC-006 | MAY | Use `ValueTask<T>` on hot paths that frequently complete synchronously. A `ValueTask` MUST NOT be awaited more than once or blocked on. | Reduces allocations on synchronous completion paths. | R (EVID-001) |

### 4.3 Caching (CACHE)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| CACHE-001 | MUST | Every cache has a bound: an expiration, a size limit, or both. | Unbounded caches are memory leaks. | R, T |
| CACHE-002 | MUST NOT | Override the default output-cache policy to cache authenticated or user-specific responses without an explicit vary-by that isolates users. | Prevents data leaking across users. | T, R |
| CACHE-003 | SHOULD | Use output caching (`AddOutputCache`, `[OutputCache]`, `.CacheOutput()`) for read-heavy, anonymous pages. Use tag-based invalidation. | Avoids re-executing the full pipeline and gives stampede protection. | R |
| CACHE-004 | SHOULD | Use `HybridCache` for application data caching, with tags for group invalidation. | L1 and L2 caching with built-in stampede protection. | R |
| CACHE-005 | SHOULD | Implement data caching as a decorator over the underlying service interface, not inside page models or repositories. | Keeps caching out of business logic (SRP, OCP, DIP). | T (architecture test, see 7.3) |
| CACHE-006 | MAY | Use the `<cache>` or `<distributed-cache>` tag helper for expensive, rarely changing page fragments. | Skips re-rendering of stable fragments. | R |

### 4.4 Razor rendering and page models (RAZOR)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| RAZOR-001 | MUST NOT | Enable Razor runtime compilation in production. | Build-time compilation is the default and avoids startup and per-view compile cost. | R, T (configuration test) |
| RAZOR-002 | MUST NOT | Perform data access or business logic in `.cshtml` files. | Views render pre-shaped data only. | T (architecture test), R |
| RAZOR-003 | SHOULD | Page models depend on abstractions (services, query handlers), not on `DbContext` directly. | Testability and separation of concerns (SRP, DIP). | T (see 7.3) |
| RAZOR-004 | SHOULD | Pass pre-shaped view models to the view. Do computation in the page model or a service. | Keeps rendering cheap and predictable. | R |
| RAZOR-005 | SHOULD NOT | Call `Html.PartialAsync` inside tight loops. Prefer the `<partial>` tag helper, or flatten the markup. | Per-call overhead multiplies per row. | R |
| RAZOR-006 | SHOULD NOT | Invoke a View Component per table row or cell. | Each invocation has non-trivial cost. Use a partial or inline markup. | R |

### 4.5 Static assets, transport, and pipeline (WEB)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| WEB-001 | SHOULD | Serve static content with `MapStaticAssets()` (.NET 9+) instead of `UseStaticFiles()`. | Build-time compression, content-based ETags, and immutable caching headers. | R |
| WEB-002 | SHOULD | Enable response compression (Brotli first, then gzip) for compressible content that `MapStaticAssets()` does not already cover. | Reduces bytes on the wire. | R |
| WEB-003 | MUST NOT | Compress HTTPS responses that reflect secrets alongside attacker-influenced input without a BREACH mitigation. | BREACH-style compression side-channel attacks. | R |
| WEB-004 | SHOULD | Enable HTTP/2 and HTTP/3 on Kestrel and front a CDN for public static content. | Multiplexing and lower latency. | R |
| WEB-005 | SHOULD | Use `asp-append-version` for assets not served via `MapStaticAssets()`. | Safe long-lived caching with cache busting. | R |
| WEB-006 | SHOULD | Order middleware deliberately and short-circuit early (static assets, health checks, output cache) before authentication and routing where safe. | Avoids unnecessary pipeline work. | R |
| WEB-007 | SHOULD | Use `preload` for critical resources and `defer` for non-critical scripts. | Improves time to first render. | R |

### 4.6 HTTP, serialization, and streaming (IO)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| IO-001 | MUST | Obtain `HttpClient` through `IHttpClientFactory` (typed or named clients). | Prevents socket exhaustion and stale DNS. | B |
| IO-002 | MUST | Reuse `JsonSerializerOptions` instances (static or injected). | New instances rebuild and cache metadata repeatedly. | A: CA1869 |
| IO-003 | SHOULD | Use `System.Text.Json` source generation for frequently serialized types. | Removes runtime reflection and reduces allocations. | R |
| IO-004 | SHOULD | Stream large payloads (`Stream`, `IAsyncEnumerable<T>`, `System.IO.Pipelines`, `DeserializeAsyncEnumerable`) instead of buffering whole bodies or result sets. | Bounded memory regardless of payload size. | R |
| IO-005 | MUST NOT | Materialize payloads that can exceed 85,000 bytes into a single `byte[]` or `string` unless the size is bounded by validation. | Objects at or above this size are placed on the Large Object Heap and are collected only with Gen2. | R, T |

### 4.7 Memory and allocation (MEM)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| MEM-001 | MUST | Dispose `IDisposable` and `IAsyncDisposable` instances you own, including `CancellationTokenSource`. Types owning disposable fields implement disposal. | Prevents resource and handle leaks. | A: CA2000 (warning), CA2213, CA1001 |
| MEM-002 | MUST | Unsubscribe event handlers from long-lived publishers (or use weak events). | A publisher's invocation list roots every subscriber. | R |
| MEM-003 | MUST | Pair every `ArrayPool<T>.Rent` with a `Return` in a `finally` block. Never use a buffer after returning it. Track logical length separately, since `Rent` can return a larger array. | Leaks degrade pooling, and use-after-return corrupts data. | R, T |
| MEM-004 | MUST NOT | Call `GC.Collect()`. | Forced collections almost always reduce throughput. | B |
| MEM-005 | MUST NOT | Declare finalizers unless directly owning unmanaged resources. Prefer `SafeHandle`. Call `GC.SuppressFinalize(this)` when a finalizer exists. | Finalizable objects survive an extra GC and delay reclamation. | A: CA1816 |
| MEM-006 | SHOULD | Pre-size collections and builders when the size is known (`new List<T>(n)`, `new Dictionary<K,V>(n)`, `new StringBuilder(n)`). | Avoids repeated grow-and-copy and LOH garbage. | R |
| MEM-007 | SHOULD | In designated hot paths, use `ReadOnlySpan<char>` slicing instead of `Substring`, `Split`, and `Trim`. | String-heavy code is the largest source of garbage. | A: CA1846 |
| MEM-008 | SHOULD | Mark lambdas `static` in hot paths, and avoid closures that capture locals. | Captures allocate closure and delegate objects. | R |
| MEM-009 | SHOULD | Use `FrozenDictionary` / `FrozenSet` for read-mostly lookups built at startup. | Faster lookups, no mutation overhead. | R |
| MEM-010 | SHOULD | Use `RecyclableMemoryStream` instead of `MemoryStream` for large or frequent buffers. | Avoids LOH churn and fragmentation. | R |
| MEM-011 | SHOULD NOT | Use `string.Intern` on unbounded or user-supplied input. Prefer an application-owned, bounded pool. | Interned strings are never collected. | R |
| MEM-012 | SHOULD | Avoid boxing on hot paths: constrain generics (`where T : IEquatable<T>`) and do not pass value types through `object` or non-generic interfaces. | Each box is a heap allocation. | R, T (allocation test) |
| MEM-013 | SHOULD NOT | Use LINQ in designated hot paths. Use loops there, and keep LINQ elsewhere for readability. | Operators allocate iterators and delegates. | R |
| MEM-014 | MAY | Use `readonly record struct` for small (about 16 bytes or less) immutable value objects such as IDs, money, and cache keys. Value-type DTOs MUST be `readonly`. | Reduces allocations. Larger or mutable structs cost more in copying than they save. | R (EVID-001) |
| MEM-015 | MAY | Use `stackalloc` for small buffers (at most about 1 KB), never inside loops, with an `ArrayPool` fallback above the threshold. | Avoids heap allocation for short-lived buffers. | A: CA2014, R (EVID-001) |
| MEM-016 | MAY | Change GC settings (Server vs. Workstation, concurrent GC, `GCHeapHardLimit`, `GCConserveMemory`). Record the change in an ADR. | Tuning is workload-specific and does not fix allocation-heavy code. | R (EVID-001) |

### 4.8 Logging and observability (OBS)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| OBS-001 | MUST | Use source-generated logging (`[LoggerMessage]`), not interpolated or concatenated log strings. | Avoids boxing and string formatting when the level is disabled. | A: CA1848 |
| OBS-002 | MUST NOT | Enable `EnableSensitiveDataLogging` or `EnableDetailedErrors` in production. | Leaks data and adds overhead. | T (configuration test), R |
| OBS-003 | SHOULD | Emit metrics and traces via OpenTelemetry (or equivalent) and track p95 and p99 latency, not averages. | Averages hide tail latency. | R |
| OBS-004 | SHOULD | Define a performance budget (for example TTFB, p95 latency, allocation rate) for each critical page. | Gives optimization work an objective target. | R |

### 4.9 Evidence and governance (EVID)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| EVID-001 | MUST | Any change applying a **MAY**-level technique includes benchmark or profile evidence (before and after) in the pull request. | Prevents speculative, readability-costly optimization. | R |
| EVID-002 | SHOULD | Hot paths are designated (documented or marked) and covered by an allocation test or benchmark. | Makes "hot path" rules objectively applicable. | R, T |
| EVID-003 | MUST | Deviations from MUST or SHOULD rules are recorded per Section 8. | Keeps the standard honest and auditable. | R |
| EVID-004 | SHOULD | Benchmarks and load tests for critical paths run in CI with regression thresholds. | Catches regressions before release. | C |

### 4.10 High-Performance Profile (HP)

The profile is **opt-in per component**. It is not part of the baseline and MUST NOT be applied project-wide. It applies only to named assemblies admitted through HP-001 to HP-007.

- The baseline rules (4.1 to 4.9) continue to apply inside HP components unless an approved ADR states otherwise.
- Admission to the profile does not waive EVID-001. Each **MAY**-level technique below still requires its own before/after evidence.
- **MUST** and **MUST NOT** in this section bind components that have adopted the profile. HP-201 and HP-202 also bind every other assembly, because they keep unsafe code out of the rest of the solution.
- Native AOT is not supported for Razor Pages or MVC. HP techniques here assume the standard CoreCLR runtime.

#### 4.10.1 Admission and isolation (HP-0xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-001 | MUST | A component adopts the profile only through an approved ADR (Section 8.1) naming the component, the performance target (metric, threshold, workload), an accountable owner, and a review date. | Keeps extreme techniques deliberate and owned. | R |
| HP-002 | MUST | The ADR includes evidence that the baseline rules (4.1 to 4.9) were applied and the target was still missed. | Most targets are met by queries, caching, and scale-out before low-level work is needed. | R |
| HP-003 | MUST | HP code lives in a dedicated assembly (`IsHighPerformanceAssembly=true`), exposed only through an interface defined outside it. The web layer MUST NOT reference HP implementation types. | Contains low-level code and keeps callers clean (DIP, ISP). | T (architecture test, 7.5), R |
| HP-004 | MUST | A simple, obviously correct **reference implementation** is retained, and equivalence tests (boundary and randomized inputs) compare it to the HP implementation. | Low-level optimizations fail in edge cases that example-based tests miss. | T (7.5) |
| HP-005 | MUST | A benchmark baseline and a CI regression gate exist before the HP implementation is merged. | Prevents unmeasured claims and later regressions. | C |
| HP-006 | MUST | HP assemblies have allocation tests (EVID-002) and run their tests on every CPU architecture deployed (for example x64 and ARM64). | Hardware-dependent behavior is invisible on a single dev machine. | T, C |
| HP-007 | SHOULD | Architectural alternatives are exhausted first: caching, read models, scale-out (HP-701), or serving the route outside Razor Pages (HP-401). | A better architecture beats a faster inner loop. | R |

#### 4.10.2 CPU and vectorization (HP-1xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-101 | SHOULD | Prefer vectorized BCL APIs (`Span<T>` helpers such as `IndexOf`, `IndexOfAny`, `SequenceEqual`, `SearchValues<T>`, `System.Numerics.Tensors`, `Vector<T>`) over hand-written intrinsics. | Maintained by the runtime team and adapts to new hardware automatically. | R |
| HP-102 | MUST | Cross-platform vector code (`Vector128<T>`, `Vector256<T>`, `Vector512<T>`) checks `IsHardwareAccelerated` and provides a scalar fallback. | Supported widths differ across CPUs and platforms. | T (7.5) |
| HP-103 | MUST NOT | Call platform intrinsics (`Sse2`, `Avx2`, `Avx512F`, `AdvSimd`, and similar) without an `IsSupported` guard and a fallback path. | Unsupported intrinsics throw `PlatformNotSupportedException`. | T (7.5), R |
| HP-104 | SHOULD | Exercise fallback paths in CI by disabling instruction sets (for example `DOTNET_EnableAVX2=0`, `DOTNET_EnableAVX512F=0`, `DOTNET_EnableHWIntrinsic=0`). | Developer hardware hides fallback bugs. | C |
| HP-105 | SHOULD | Handle tails and alignment explicitly, and test lengths around the vector width (0, 1, width minus 1, width, width plus 1). | Boundary handling is the most common vector bug. | T |
| HP-106 | SHOULD NOT | Apply `AggressiveInlining` or `AggressiveOptimization` without benchmark proof. Note that `AggressiveOptimization` opts the method out of tiered compilation and dynamic PGO. | Can slow code that the JIT would otherwise optimize better. | R (EVID-001) |

#### 4.10.3 Unsafe and low-level memory (HP-2xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-201 | MUST NOT | Use `unsafe` code, `Unsafe`, `MemoryMarshal`, `NativeMemory`, `Marshal.AllocHGlobal`, or `System.Runtime.Intrinsics` outside HP assemblies. | Confines memory-safety risk to reviewed, isolated code. | B (`BannedSymbols.NonHighPerformance.txt`, 6.4), compiler |
| HP-202 | MUST | `AllowUnsafeBlocks` is enabled only in HP assemblies. | Makes HP-201 enforceable at build time. | Build target (6.4) |
| HP-203 | MUST | Every `unsafe` block, and every use of `Unsafe` or `MemoryMarshal`, has a comment stating the invariant relied upon (bounds, lifetime, alignment, aliasing) and a test covering the boundary conditions. | The compiler no longer verifies these invariants. | R, T |
| HP-204 | MUST | Unmanaged memory is owned by a type that releases it deterministically (`IDisposable` with `SafeHandle` or equivalent). Raw pointers MUST NOT escape the HP assembly. | Prevents leaks and dangling pointers. | R |
| HP-205 | MUST NOT | Use `[SkipLocalsInit]` where `stackalloc` or rented memory could be read before being written. | Uninitialized memory exposes stale data and produces non-deterministic behavior. | R |
| HP-206 | SHOULD | Prefer `Span<T>`, `ref struct`, and `ref readonly` APIs over raw pointers. Use pointers only where measurement shows spans cannot meet the target. | Spans keep memory safety with comparable performance in most cases. | R (EVID-001) |
| HP-207 | SHOULD | Use `GC.AllocateArray<T>(length, pinned: true)` (Pinned Object Heap) for long-lived pinned buffers instead of pinning ordinary arrays with `GCHandle`. | Avoids heap fragmentation. | R |

#### 4.10.4 Concurrency (HP-3xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-301 | SHOULD | Use `System.Threading.Channels` for producer/consumer pipelines. | Efficient, async-friendly, and supports backpressure. | R |
| HP-302 | MUST NOT | Use unbounded channels or queues fed by external input. Choose an explicit capacity and full-mode policy. | Unbounded queues are memory leaks (CACHE-001). | T, R |
| HP-303 | MUST NOT | Use unbounded parallelism in a request path. Set `MaxDegreeOfParallelism` (for example on `Parallel.ForEachAsync`). | Prevents one request from exhausting the thread pool and database connections. | R |
| HP-304 | SHOULD | Prefer `System.Collections.Concurrent`, `ImmutableInterlocked`, and `Interlocked` over custom lock-free structures. Build custom ones only when benchmarks show contention. | Custom lock-free code is easy to get subtly wrong. | R (EVID-001) |
| HP-305 | MUST | Lock-free code documents its memory-ordering reasoning and has multi-threaded stress tests run repeatedly and under varying core counts. | Races often appear only under specific timing or hardware. | T |
| HP-306 | SHOULD | Avoid false sharing: keep frequently written per-thread or per-shard state on separate cache lines (typically 64 bytes). | Cache-line contention can erase parallel speedups. | R, C |
| HP-307 | MAY | Raise the thread-pool minimum thread count with load-test evidence. It MUST NOT be used to mask blocking calls (ASYNC-001). | Reduces ramp-up delay for bursty load. | R (EVID-001) |

#### 4.10.5 Server and transport (HP-4xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-401 | SHOULD | Serve endpoints with extreme throughput or latency requirements from minimal APIs, raw endpoints, or a separate service rather than through Razor Pages. | Avoids rendering and model-binding overhead and isolates HP code from the page layer. | R |
| HP-402 | MAY | On such endpoints, read with `Request.BodyReader` and write with `Response.BodyWriter` (`PipeReader` / `PipeWriter`), following the pipelines contract (`Advance`, `FlushAsync`, `Complete`). | Removes intermediate buffering and copies. | R (EVID-001) |
| HP-403 | SHOULD | Set Kestrel limits explicitly (concurrent connections, request body size, header limits, minimum data rates, timeouts) and verify them under load. | Defaults are general-purpose and not tuned for the workload. | R, C |
| HP-404 | SHOULD | Keep the middleware pipeline for HP routes minimal, using endpoint-specific policies and early short-circuiting. | Every middleware adds per-request cost. | R |

#### 4.10.6 Runtime, JIT, and GC (HP-5xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-501 | MAY | Tune JIT and startup behavior (ReadyToRun, composite images, tiered-compilation settings, dynamic PGO configuration) with both startup and steady-state measurements. | Trades startup time, peak throughput, and image size. | R (EVID-001) |
| HP-502 | SHOULD | For latency-critical services, run an explicit warm-up that exercises hot paths and hold readiness until it completes. | Avoids first-request JIT and cache-miss latency spikes. | R, T |
| HP-503 | MAY | Tune the GC beyond MEM-016: heap count and affinity (`GCHeapCount`, `GCHeapAffinitizeMask`, `GCNoAffinitize`), gen0 budget (`GCgen0size`), DATAS versus fixed heaps. Requires production-like hardware and container limits, plus an ADR. | Results depend heavily on core count, container limits, and allocation pattern. | R, C (EVID-001) |
| HP-504 | MUST NOT | Use `GC.TryStartNoGCRegion` in a request path unless allocation is provably bounded below the requested size and `EndNoGCRegion` is called in a `finally` block. | Exceeding the budget ends the region and can cause a long, unplanned collection. | R, T (7.6). Procedure: RB-006 |

#### 4.10.7 Data tier and serialization (HP-6xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-601 | MAY | Use ADO.NET or Dapper (for example `CommandBehavior.SequentialAccess`, streaming `DbDataReader`) for read-heavy queries when EF projection is demonstrably insufficient. It MUST remain behind the same query abstraction. | Less materialization overhead than the full EF pipeline. | R (EVID-001) |
| HP-602 | MUST | All SQL in HP data code is parameterized. User input MUST NOT be concatenated into SQL. | Raw data access removes ORM protections against injection. | A: CA2100, R |
| HP-603 | MAY | Use provider bulk APIs (`SqlBulkCopy` or the provider equivalent) for large inserts. | Orders of magnitude faster than row-by-row inserts. | R (EVID-001) |
| HP-604 | SHOULD | Offload read-heavy workloads to read models (CQRS projections) or read replicas, and document consistency expectations. | Scales reads independently of writes. | R |
| HP-605 | MUST NOT | Let (instance count multiplied by max pool size) exceed the database's connection limit. Validate under load. | Connection exhaustion causes outages that look like application failures. | R, C |
| HP-606 | MAY | Use binary formats (MessagePack, Protobuf, MemoryPack) for internal service-to-service or cache payloads. Public contracts stay on versioned JSON unless an ADR states otherwise. | Smaller payloads and lower serialization cost. | R (EVID-001) |
| HP-607 | MUST | Binary or hand-written serialization has a schema-evolution strategy (versioning and compatibility tests). | Cached and in-flight payloads outlive deployments. | T |
| HP-608 | MAY | Use hand-written `Utf8JsonReader` / `Utf8JsonWriter` paths, with round-trip equivalence tests against `System.Text.Json` (HP-004). | Removes the generic serializer's overhead on hot paths. | T, R (EVID-001) |

#### 4.10.8 Scale-out and measurement (HP-7xx)

| ID | Level | Statement | Rationale | Enforcement |
|---|---|---|---|---|
| HP-701 | SHOULD | Document the scale-out strategy (stateless instances, L2 distributed cache, partition keys, CDN or edge caching) before relying on single-instance optimization alone. | Single-instance limits eventually bind. | R |
| HP-702 | SHOULD | Maintain a capacity model (target RPS, per-instance throughput, headroom). | Turns performance targets into capacity decisions. | R |
| HP-703 | MUST | HP benchmarks use BenchmarkDotNet in Release configuration on consistent hardware with `[MemoryDiagnoser]`, with results archived. Cover each deployed CPU architecture. | Reproducible, comparable results. | C |
| HP-704 | SHOULD | For CPU-level work, use hardware counters (cache misses, branch mispredictions) where the platform supports them. | Shows why a change helped, not just that it did. | R |
| HP-705 | MUST | Load tests report p50, p95, p99, p99.9, and error rate, run in a production-like environment, and avoid coordinated omission (open-model or constant-arrival-rate load generators). | Closed-loop tests hide tail latency. | C |
| HP-706 | MUST | HP components are re-benchmarked on each major .NET release and at each ADR review date. The optimization is removed if the BCL or runtime has caught up. | Hardware-specific and workaround code ages poorly. | R, C (scheduled) |

---

## 5. Runbooks (instructions)

### RB-001: Triage a slow Razor Page

1. Reproduce under realistic data volume. Record the baseline (TTFB, p95).
2. Check the database first: enable EF Core logging (development only), use a query counter (7.4), or measure statements, rows, and logical reads per request with `tools/dbcost.ps1`. Time requests with `tools/measure.ps1`. Look for N+1 (DATA-003), missing projections (DATA-002), and unbounded results (DATA-004).
3. Check thread-pool health: `dotnet-counters monitor --name <process> --counters System.Runtime` (look at thread-pool queue length and thread count). Growth under load suggests blocking (ASYNC-001).
4. Capture a CPU trace if the database and thread pool look healthy: `dotnet-trace collect -p <pid>`.
5. Fix the largest contributor only. Re-measure. Repeat.
6. Consider caching (Section 4.3) only after the underlying work is efficient.

### RB-002: Investigate high allocation rate or GC pressure

1. Observe under load (`tools/measure.ps1` can drive the requests): `dotnet-counters monitor --name <process> --counters System.Runtime` (allocation rate, Gen0/1/2 collection counts, GC heap size, LOH size).
2. Capture an allocation trace: `dotnet-trace collect -p <pid> --profile gc-verbose`, or use the Visual Studio allocation profiler or PerfView.
3. Rank types by allocated bytes. Select the top contributors only.
4. Reproduce the hot path in BenchmarkDotNet with `[MemoryDiagnoser]`.
5. Apply the smallest change (Section 4.7). Re-run the benchmark and attach before/after to the PR (EVID-001).
6. Add an allocation test or benchmark regression gate (7.2, EVID-002, EVID-004).

### RB-003: Investigate memory growth or a suspected leak

1. Confirm the symptom: `gc-heap-size` and `gen-2-gc-count` trending upward under steady load.
2. Take a baseline snapshot: `dotnet-gcdump collect -p <pid> -o before.gcdump`.
3. Run steady load for a defined period. Take a second snapshot: `-o after.gcdump`.
4. Diff the snapshots (Visual Studio or PerfView). Identify the types that grew, then follow retention paths to the root.
5. Common roots: event subscriptions (MEM-002), unbounded caches (CACHE-001), undisposed resources (MEM-001), static collections.
6. Fix the root. Verify with a new before/after pair.

### RB-004: Introduce a MAY-level optimization

1. Identify the hot path (EVID-002) and write the benchmark first.
2. Record the baseline: time, allocated bytes, Gen0/1/2 per operation.
3. Implement behind the existing interface so callers do not change (DIP).
4. Re-run the benchmark. Keep the change only if the improvement is material.
5. Add a comment explaining why the code is unusual, with a link to the benchmark result.
6. Add an allocation or benchmark test (7.2) and open the PR with evidence (EVID-001).

### RB-005: Adopt the High-Performance Profile for a component

1. Confirm the baseline rules (4.1 to 4.9) are applied and the target is still missed, with measurements (HP-002).
2. Evaluate architectural alternatives first: caching, read models, scale-out, or moving the route off Razor Pages (HP-007, HP-401, HP-701).
3. Write the ADR (Section 8.1): target metric and threshold, owner, techniques requested (by HP rule ID), review date. Obtain approval (HP-001).
4. Create the dedicated assembly (6.4). Define the interface outside it, and add the architecture test (7.5) (HP-003).
5. Keep or write the simple reference implementation. Write equivalence tests and benchmarks before the optimized code (HP-004, HP-005).
6. Implement the optimized version. Guard intrinsics, document invariants, and test boundaries (HP-102, HP-103, HP-203, HP-105).
7. Add CI coverage: fallback matrix (HP-104), every deployed architecture (HP-006), benchmark gate (HP-703), and a load test with tail percentiles (HP-705).
8. Re-measure against the ADR target. If the improvement is not material, revert and record the outcome in the ADR.
9. Schedule the review date (HP-706).

### RB-006: Build and verify a GC-free hot path

**What "GC-free" means here.** .NET has no switch that disables the garbage collector. A GC-free hot path is one that performs **no managed allocations in steady state**, so no collection is triggered while it runs. A no-GC region (`GC.TryStartNoGCRegion`) can add a bounded safety net, but it is not a substitute for removing allocations.

**Prerequisites.** The component has been admitted to the profile (RB-005, HP-001) and its ADR states the target in measurable terms, for example "zero bytes allocated per operation and zero GCs during steady-state load, with p99 under X ms".

**Scope.** Apply this to a designated hot path only (EVID-002). The rest of the application stays on the baseline, and cold paths are allowed to allocate.

1. **Define the target and the boundary.**
   - State the target as a number: bytes allocated per operation (ideally 0), GCs permitted during the measured window (ideally 0 for Gen0, Gen1, and Gen2), and the latency budget (OBS-004).
   - Mark the entry and exit of the path, including anything it awaits or calls.

2. **Baseline the current behavior.**
   - Benchmark with BenchmarkDotNet and `[MemoryDiagnoser]` to record allocated bytes per operation and Gen0/1/2 collections per 1,000 operations (HP-703).
   - Under a production-like load, observe allocation rate and collection counts with `dotnet-counters`, and attribute allocations to types with `dotnet-trace` (see RB-002).

3. **Remove allocations, highest yield first.** Re-measure after each change.
   - **Hidden allocations:** boxing, closures (use `static` lambdas), LINQ, `params` arrays, boxed enumerators, delegate creation, string concatenation and interpolation, `ToString`, `Substring`, and `Split` (MEM-007, MEM-008, MEM-012, MEM-013).
   - **Buffers and objects:** rent from `ArrayPool<T>` or `ObjectPool<T>` with `try`/`finally` returns (MEM-003), preallocate at startup, and use fixed-capacity buffers or ring buffers on the path. Prefer `RecyclableMemoryStream` over `MemoryStream` (MEM-010).
   - **Data shape:** small `readonly struct` types and arrays of structs instead of one object per item (MEM-014), and `FrozenDictionary` or `FrozenSet` for lookups (MEM-009).
   - **Async:** each `await` that actually suspends can allocate on current runtimes. Keep the hot path synchronous where practical, complete synchronously on the fast path, and use `ValueTask` where it helps (ASYNC-006). Re-benchmark on .NET 11, where runtime async changes this cost.
   - **Logging and telemetry:** use `[LoggerMessage]` (OBS-001), check `IsEnabled` before building tags, and avoid creating activities that nothing listens to.
   - **Exceptions:** do not use exceptions for control flow on the path. Use `Try*` patterns.
   - **Framework and library calls:** benchmark every call on the path. Prefer span-based and `Try*` overloads, and replace or wrap third-party calls that allocate.

4. **Warm up before measuring.**
   - Run enough iterations to finish JIT tiering and populate pools, caches, and lazily initialized state, since all of these allocate on first use (HP-501, HP-502).
   - Measure in **Release** configuration on the target hardware.

5. **Verify zero allocation.**
   - Use the allocation assertion in 7.6. For a single-threaded path, `GC.GetAllocatedBytesForCurrentThread()` is sufficient. For multi-threaded paths, compare `GC.GetTotalAllocatedBytes(precise: true)` before and after.
   - Run the assertion over many iterations so rare allocations show up.

6. **Verify no collections.**
   - Compare `GC.CollectionCount(0)`, `(1)`, and `(2)` before and after a long run (the test in 7.6). Run this test serially, because collection counts are process-wide and other tests can disturb them.
   - Confirm the same under a production-like load test with `dotnet-counters`.

7. **Decide whether a no-GC region is still needed.**
   - If steady-state allocation is zero, a no-GC region is usually unnecessary.
   - Use one only for a bounded section with small, known residual allocation, such as a per-batch or per-tick loop. Do not use it per request (HP-504).
   - Size the budget from measurement: peak allocation for the section multiplied by a safety margin. Pass a `lohSize` when large objects are involved. The request fails if the size exceeds what the runtime allows, and exceeding the budget at runtime ends the region.
   - Treat the budget as memory reserved up front, and check it against container limits (HP-503, MEM-016).
   - Start the region after warm-up, and always end it in a `finally` block that checks `GCSettings.LatencyMode` first. Use the helper in 7.6.
   - Do not call `GC.Collect()` to "reset" afterwards (MEM-004). When the region ends, normal collections resume, so schedule region boundaries at low-load points.

8. **Lock it in with CI gates.**
   - Add the allocation test and the GC-count test from 7.6 to the HP test project, and run them in the HP fallback matrix and on every deployed architecture (HP-006, HP-104).
   - Keep a benchmark whose allocated-bytes column is compared against the baseline, so any allocation regression fails the build (HP-005, EVID-004).

9. **Monitor in production.**
   - Watch Gen0/1/2 collection counts, allocation rate, and GC pause time. The built-in runtime metrics (for example the `dotnet.gc.*` family) work with OpenTelemetry. Verify the exact metric names for your runtime version.
   - Alert on any rise in collections during steady state, and on no-GC regions ending early.

10. **Record the result.** Update the ADR with the measured outcome and the next review date (HP-706). If zero allocation cannot be reached, document the residual allocation per operation and the effect on p99, and choose between accepting it, reducing Gen2 and LOH activity only, moving the data to unmanaged memory under HP-204, or isolating the component into a separate service.

**Common pitfalls**

- Measuring in Debug, or without warm-up, so JIT and first-use allocations dominate.
- Reading only the current thread's allocation counter for work that runs on other threads.
- Assuming a pooled design is free. Retained buffers raise the memory footprint, and a buffer that is not returned silently defeats pooling.
- Using `stackalloc` or `Span<T>` across an `await`. Neither can cross it.
- Trusting a library's documentation instead of benchmarking its allocations.
- Treating DATAS or other GC settings as a substitute for removing allocations (MEM-016, HP-503).

**Exit criteria**

- [ ] Target recorded in the ADR and met in the allocation test (zero bytes per operation, or the documented residual).
- [ ] GC-count test passes, and a production-like load test shows no collections on the path.
- [ ] Any no-GC region is sized from measurement, ended in `finally`, and covered by the helper's tests.
- [ ] CI gates (allocation test, GC-count test, benchmark allocation comparison) are in place on every deployed architecture.
- [ ] Production monitoring and alerts are configured.
- [ ] Review date is set (HP-706).

---

## 6. Build configuration

The installer places the configuration and tooling that implement this section in your repository:

| File | Purpose |
|---|---|
| `performance.globalconfig` (repository root) | Analyzer severities for the rules in 6.2 |
| `BannedSymbols.txt` (repository root) | Banned APIs of 6.3 (needs the BannedApiAnalyzers package) |
| `BannedSymbols.NonHighPerformance.txt` (repository root) | Low-level APIs banned outside HP assemblies (6.4) |
| `Directory.Build.targets.sample` (repository root) | The HP-201/HP-202 guard of 6.4: rename to `Directory.Build.targets` when you adopt the High-Performance Profile |
| `tools/scan.sh` | Counts, in tracked production code, the patterns these rules are about (a count is a lead, not a finding) |
| `tools/summarize-analyzers.py` | Summarizes analyzer output by rule and project |
| `tools/measure.ps1` | Times page requests (cold and warm) |
| `tools/dbcost.ps1` | Reports SQL statements, rows, and logical reads per request |
| `tools/static-files.ps1` | Measures bytes and server CPU per static file and encoding |
| `docs/performance/ADR-workstation-gc.md` | Template for the GC-mode decision (MEM-016) |
| `docs/performance/MEMORY-BUDGET.md` | Template for budgeting memory under a host cap |
| `docs/performance/PERFORMANCE-PLAN.md` | Phased adoption plan for this standard |

### 6.1 Project settings

```xml
<!-- Directory.Build.props -->
<Project>
  <PropertyGroup>
    <EnableNETAnalyzers>true</EnableNETAnalyzers>
    <AnalysisLevel>latest</AnalysisLevel>
    <AnalysisMode>Recommended</AnalysisMode>
    <Nullable>enable</Nullable>
    <!-- HP-202: only high-performance assemblies may override this (see 6.4) -->
    <AllowUnsafeBlocks>false</AllowUnsafeBlocks>
    <!-- Enable once the existing backlog is clean -->
    <!-- <TreatWarningsAsErrors>true</TreatWarningsAsErrors> -->
  </PropertyGroup>

  <ItemGroup>
    <!-- Pin exact versions (Central Package Management recommended) -->
    <PackageReference Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" Version="x.y.z" PrivateAssets="all" />
    <PackageReference Include="Microsoft.VisualStudio.Threading.Analyzers" Version="x.y.z" PrivateAssets="all" />
    <AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.txt" />
  </ItemGroup>
</Project>
```

### 6.2 `.editorconfig` (or `performance.globalconfig`)

The same entries can be placed in `.editorconfig` or loaded as a global analyzer config (`performance.globalconfig`, added as `<GlobalAnalyzerConfigFiles Include="..." />`). A global config is convenient for rolling the rules out first as warnings (see `docs/performance/PERFORMANCE-PLAN.md`).

```ini
[*.cs]

# ---- MUST-level rules: build errors ----
dotnet_diagnostic.CA1848.severity = error    # OBS-001   use LoggerMessage delegates
dotnet_diagnostic.CA2016.severity = error    # ASYNC-002 forward CancellationToken
dotnet_diagnostic.CA1869.severity = error    # IO-002    cache and reuse JsonSerializerOptions
dotnet_diagnostic.CA2213.severity = error    # MEM-001   disposable fields should be disposed
dotnet_diagnostic.CA1001.severity = error    # MEM-001   types owning disposables should be disposable
dotnet_diagnostic.CA1816.severity = error    # MEM-005   call GC.SuppressFinalize correctly
dotnet_diagnostic.VSTHRD002.severity = error # ASYNC-001 avoid problematic synchronous waits
dotnet_diagnostic.VSTHRD100.severity = error # ASYNC-003 avoid async void methods
dotnet_diagnostic.RS0030.severity = error    # B         banned APIs (BannedSymbols.txt)

# ---- Noisy but valuable: warning until backlog is clean ----
dotnet_diagnostic.CA2000.severity = warning  # MEM-001   dispose objects before losing scope

# ---- SHOULD-level rules: warnings ----
dotnet_diagnostic.CA1851.severity = warning  # possible multiple enumeration
dotnet_diagnostic.CA1835.severity = warning  # prefer Memory-based Stream overloads
dotnet_diagnostic.CA1846.severity = warning  # MEM-007   prefer AsSpan over Substring
dotnet_diagnostic.CA1829.severity = warning  # use Length/Count instead of Count()
dotnet_diagnostic.CA1860.severity = warning  # avoid Enumerable.Any() when Length/Count exists
dotnet_diagnostic.CA1861.severity = warning  # avoid constant arrays as arguments
dotnet_diagnostic.CA1862.severity = warning  # use StringComparison overloads
dotnet_diagnostic.CA1854.severity = warning  # prefer TryGetValue
dotnet_diagnostic.CA1859.severity = warning  # use concrete types when possible
dotnet_diagnostic.CA1870.severity = warning  # use a cached SearchValues instance

# ---- MAY-level guard rails ----
dotnet_diagnostic.CA2014.severity = error    # MEM-015   do not stackalloc in loops
dotnet_diagnostic.CA2100.severity = error    # HP-602    review SQL queries for security vulnerabilities
```

> Verify each diagnostic ID against the analyzer versions pinned in your build. IDs and default severities occasionally change between SDK releases.

### 6.3 `BannedSymbols.txt`

```
# ASYNC-001: do not block on tasks
P:System.Threading.Tasks.Task`1.Result;Do not block on tasks; use await (ASYNC-001)
M:System.Threading.Tasks.Task.Wait();Do not block on tasks; use await (ASYNC-001)
M:System.Threading.Tasks.Task.Wait(System.Int32);Do not block on tasks; use await (ASYNC-001)
M:System.Threading.Tasks.Task.Wait(System.TimeSpan);Do not block on tasks; use await (ASYNC-001)
M:System.Threading.Tasks.Task.WaitAll(System.Threading.Tasks.Task[]);Do not block on tasks; use await Task.WhenAll (ASYNC-001)
M:System.Runtime.CompilerServices.TaskAwaiter.GetResult();Do not block on tasks; use await (ASYNC-001)
M:System.Runtime.CompilerServices.TaskAwaiter`1.GetResult();Do not block on tasks; use await (ASYNC-001)

# MEM-004: do not force collections
M:System.GC.Collect();Do not force garbage collection (MEM-004)
M:System.GC.Collect(System.Int32);Do not force garbage collection (MEM-004)
M:System.GC.Collect(System.Int32,System.GCCollectionMode);Do not force garbage collection (MEM-004)

# IO-001: use IHttpClientFactory
M:System.Net.Http.HttpClient.#ctor;Use IHttpClientFactory (IO-001)
M:System.Net.Http.HttpClient.#ctor(System.Net.Http.HttpMessageHandler);Use IHttpClientFactory (IO-001)
M:System.Net.Http.HttpClient.#ctor(System.Net.Http.HttpMessageHandler,System.Boolean);Use IHttpClientFactory (IO-001)
```

> After adding entries, confirm each one fires by introducing a deliberate violation in a scratch file. Test projects that legitimately need `new HttpClient()` should suppress `RS0030` at the project level with a comment, not by weakening the rule for production code.

### 6.4 High-Performance assemblies (HP-003, HP-201, HP-202)

An HP assembly opts in explicitly in its project file:

```xml
<!-- src/MyApp.HighPerformance/MyApp.HighPerformance.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <IsHighPerformanceAssembly>true</IsHighPerformanceAssembly>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  </PropertyGroup>
</Project>
```

`Directory.Build.targets` bans the low-level APIs everywhere else and fails the build if unsafe blocks are enabled outside an HP assembly:

```xml
<!-- Directory.Build.targets -->
<Project>
  <ItemGroup Condition="'$(IsHighPerformanceAssembly)' != 'true'">
    <AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.NonHighPerformance.txt" />
  </ItemGroup>

  <!-- HP-202 guard -->
  <Target Name="GuardUnsafeBlocks" BeforeTargets="CoreCompile"
          Condition="'$(AllowUnsafeBlocks)' == 'true' and '$(IsHighPerformanceAssembly)' != 'true'">
    <Error Code="HP202"
           Text="AllowUnsafeBlocks is only permitted in high-performance assemblies (HP-202)." />
  </Target>
</Project>
```

`BannedSymbols.NonHighPerformance.txt`:

```
# HP-201: low-level APIs are allowed only in high-performance assemblies
T:System.Runtime.CompilerServices.Unsafe;Allowed only in high-performance assemblies (HP-201)
T:System.Runtime.InteropServices.MemoryMarshal;Allowed only in high-performance assemblies (HP-201)
T:System.Runtime.InteropServices.NativeMemory;Allowed only in high-performance assemblies (HP-201)
M:System.Runtime.InteropServices.Marshal.AllocHGlobal(System.Int32);Allowed only in high-performance assemblies (HP-201)
M:System.Runtime.InteropServices.Marshal.AllocHGlobal(System.IntPtr);Allowed only in high-performance assemblies (HP-201)
N:System.Runtime.Intrinsics;Allowed only in high-performance assemblies (HP-201)
```

> Confirm each entry fires with a deliberate violation, as in 6.3. If your solution legitimately needs a banned type outside an HP assembly (for example `MemoryMarshal.TryGetArray` in a library), move that code into an HP assembly rather than weakening the ban.

---

## 7. Automated verification examples

### 7.1 Why tests are part of the standard

Analyzers catch syntax-level violations. Tests catch design-level and runtime-level ones: dependencies, query counts, and allocations.

### 7.2 Allocation assertion for a designated hot path (MEM, EVID-002)

```csharp
public sealed class LineCounterAllocationTests
{
    [Fact]
    public void Count_does_not_allocate_in_steady_state()
    {
        var sut = new LineCounter();
        ReadOnlySpan<byte> data = "a\nb\nc\n"u8;

        // Warm up so JIT and tiering do not skew the measurement.
        for (var i = 0; i < 100; i++) sut.Count(data);

        var before = GC.GetAllocatedBytesForCurrentThread();
        sut.Count(data);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }
}
```

Run allocation tests in **Release** configuration. Debug builds and tiered JIT can distort results.

### 7.3 Architecture tests (CACHE-005, RAZOR-003)

Using [NetArchTest.Rules](https://github.com/BenMorris/NetArchTest):

```csharp
public sealed class ArchitectureTests
{
    private static readonly Assembly Web = typeof(Program).Assembly;

    [Fact]
    public void PageModels_do_not_depend_on_EF_Core()
    {
        var result = Types.InAssembly(Web)
            .That().Inherit(typeof(PageModel))
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "RAZOR-003 violated by: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Caching_lives_only_in_decorators()
    {
        var result = Types.InAssembly(Web)
            .That().DoNotHaveNameEndingWith("Cached", StringComparison.Ordinal)
            .And().DoNotResideInNamespace("MyApp.Infrastructure.Caching")
            .ShouldNot().HaveDependencyOn("Microsoft.Extensions.Caching.Hybrid")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "CACHE-005 violated by: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
```

Adjust namespaces and naming conventions to match your solution.

### 7.4 Query-count assertion for N+1 detection (DATA-003)

```csharp
public sealed class QueryCounter : DbCommandInterceptor
{
    private int _count;
    public int Count => _count;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
```

Register the interceptor on the test `DbContext`, exercise the handler, and assert an upper bound:

```csharp
Assert.True(counter.Count <= 2, $"DATA-003: expected at most 2 queries, got {counter.Count}");
```

### 7.5 High-Performance Profile tests (HP-003, HP-004, HP-102, HP-103, HP-104, HP-105)

**Equivalence against the reference implementation**, including vector-width boundaries and randomized inputs:

```csharp
public sealed class LineCounterEquivalenceTests
{
    private readonly ILineCounter _reference = new ReferenceLineCounter(); // simple, obviously correct
    private readonly ILineCounter _optimized = new SimdLineCounter();      // HP implementation

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(4096)]
    public void Matches_reference_at_vector_boundaries(int length)
    {
        var data = MakeInput(length, seed: length);
        Assert.Equal(_reference.Count(data), _optimized.Count(data));
    }

    [Fact]
    public void Matches_reference_for_randomized_inputs()
    {
        var rng = new Random(12345);
        for (var i = 0; i < 1_000; i++)
        {
            var data = MakeInput(rng.Next(0, 10_000), seed: rng.Next());
            Assert.Equal(_reference.Count(data), _optimized.Count(data));
        }
    }

    private static byte[] MakeInput(int length, int seed)
    {
        var rng = new Random(seed);
        var data = new byte[length];
        for (var i = 0; i < data.Length; i++)
            data[i] = rng.Next(4) == 0 ? (byte)'\n' : (byte)'a';
        return data;
    }
}
```

Consider a property-based library (for example FsCheck) for broader input generation.

**Fallback coverage (HP-104).** Run the same test suite in CI as a matrix with instruction sets disabled, so scalar and narrower-vector paths are exercised:

```yaml
# Pseudocode: one job per row of the matrix
- env: {}                                  # default hardware path
- env: { DOTNET_EnableAVX512F: "0" }       # forces 256-bit paths
- env: { DOTNET_EnableAVX2: "0" }          # forces 128-bit paths
- env: { DOTNET_EnableHWIntrinsic: "0" }   # forces scalar fallbacks
```

**Isolation (HP-003).** The web layer must not depend on HP implementation types:

```csharp
[Fact]
public void Web_layer_does_not_depend_on_HighPerformance_assembly()
{
    var result = Types.InAssembly(typeof(Program).Assembly)
        .ShouldNot().HaveDependencyOn("MyApp.HighPerformance")
        .GetResult();

    Assert.True(result.IsSuccessful,
        "HP-003 violated by: " + string.Join(", ", result.FailingTypeNames ?? []));
}
```

Register the HP implementation behind its interface in the composition root. If the composition root is the web project, exclude the registration class from this test (or place registration in a separate bootstrap assembly).

### 7.6 GC-free hot path tests and no-GC region helper (RB-006, HP-504)

**Steady-state allocation and collection test.** Collection counts are process-wide, so this class must not run in parallel with other tests (an xUnit collection with parallelization disabled). Run it in Release configuration.

```csharp
[CollectionDefinition(nameof(SerialPerformanceTests), DisableParallelization = true)]
public sealed class SerialPerformanceTests;

[Collection(nameof(SerialPerformanceTests))]
public sealed class OrderMatcherGcTests
{
    private const int WarmupIterations = 10_000;
    private const int MeasuredIterations = 1_000_000;

    [Fact]
    public void Process_allocates_nothing_and_triggers_no_collections_in_steady_state()
    {
        var sut = new OrderMatcher(capacity: 4096);   // preallocates its buffers
        var input = TestInputs.TypicalOrder();

        // Warm up: finish JIT tiering and populate pools and caches.
        for (var i = 0; i < WarmupIterations; i++)
            sut.Process(input);

        var gen0 = GC.CollectionCount(0);
        var gen1 = GC.CollectionCount(1);
        var gen2 = GC.CollectionCount(2);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < MeasuredIterations; i++)
            sut.Process(input);

        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
        Assert.Equal(gen0, GC.CollectionCount(0));
        Assert.Equal(gen1, GC.CollectionCount(1));
        Assert.Equal(gen2, GC.CollectionCount(2));
    }
}
```

For a path that runs on multiple threads, replace the per-thread counter with `GC.GetTotalAllocatedBytes(precise: true)` before and after the run.

**No-GC region helper.** Guarantees the region is ended in `finally` semantics via `using`, and never throws when the region has already ended early:

```csharp
public readonly struct NoGcRegionScope : IDisposable
{
    private readonly bool _started;

    private NoGcRegionScope(bool started) => _started = started;

    /// <summary>True only while the runtime is still inside the no-GC region.</summary>
    public bool IsActive => _started && GCSettings.LatencyMode == GCLatencyMode.NoGCRegion;

    public static NoGcRegionScope TryEnter(long totalSize)
    {
        try
        {
            return new NoGcRegionScope(GC.TryStartNoGCRegion(totalSize));
        }
        catch (ArgumentOutOfRangeException)
        {
            // Requested size exceeds what the runtime allows.
            return new NoGcRegionScope(started: false);
        }
        catch (InvalidOperationException)
        {
            // Already inside a no-GC region.
            return new NoGcRegionScope(started: false);
        }
    }

    public void Dispose()
    {
        // The region ends on its own if the budget is exceeded or a GC is induced.
        // Calling EndNoGCRegion then would throw, so check the mode first.
        if (IsActive)
            GC.EndNoGCRegion();
    }
}
```

Usage at a batch or tick boundary (never per request, HP-504):

```csharp
using var region = NoGcRegionScope.TryEnter(totalSize: 64L * 1024 * 1024);
RunBatch();
// Record a metric if !region.IsActive here: the budget was exceeded or the region failed to start.
```

Add a test that deliberately allocates past the budget and asserts `IsActive` becomes false and `Dispose` does not throw. Keep that test small (a budget of a few megabytes) and run it in the serial collection.

---

## 8. Exceptions and deviations

A deviation from a **MUST** rule requires an approved exception. A deviation from a **SHOULD** rule requires a note in the PR, and an ADR when it affects shared code.

Exception ADR template:

```markdown
# ADR-NNN: Exception to <RULE-ID> for <component>

- **Status:** Proposed | Accepted | Superseded
- **Date:** YYYY-MM-DD
- **Owner:** <name>
- **Rule:** <RULE-ID> and its statement
- **Scope:** <files, assembly, or endpoint>
- **Reason:** why the rule cannot be followed here
- **Evidence:** benchmark, profile, or constraint (link)
- **Mitigation:** what reduces the risk of the deviation
- **Expiry or review date:** when this exception is re-evaluated
```

Suppressions in code reference the ADR:

```csharp
#pragma warning disable VSTHRD002 // ADR-014: sync wait required by legacy plugin contract
```

### 8.1 High-Performance Profile adoption ADR (HP-001)

Adopting the profile for a component is itself a recorded decision:

```markdown
# ADR-NNN: Adopt High-Performance Profile for <component>

- **Status:** Proposed | Accepted | Superseded
- **Date:** YYYY-MM-DD
- **Owner:** <name>
- **Component / assembly:** <name and path>
- **Target:** <metric, threshold, workload, e.g. p99 under 20 ms at 5,000 RPS>
- **Baseline evidence:** measurements with all baseline rules applied (link) (HP-002)
- **Alternatives considered:** caching, read models, scale-out, moving the route off
  Razor Pages, and why each is insufficient (HP-007)
- **Techniques requested:** HP rule IDs (e.g. HP-102, HP-402) with the evidence that
  justifies each MAY-level one (EVID-001)
- **Isolation:** assembly name, interface location, architecture test (HP-003)
- **Verification:** reference implementation, equivalence tests, benchmarks, CI gates,
  architectures covered (HP-004 to HP-006, HP-703)
- **Risks and mitigations:** safety, portability, maintainability
- **Review date:** at most 12 months, or the next major .NET release (HP-706)
```

---

## 9. Pull request checklist

- [ ] No blocking calls on tasks (`ASYNC-001`), and `CancellationToken` is forwarded (`ASYNC-002`).
- [ ] No queries in loops, and no unbounded result sets (`DATA-003`, `DATA-004`).
- [ ] Read-only queries project and use `AsNoTracking()` (`DATA-001`, `DATA-002`).
- [ ] New caches are bounded, and user-specific responses are not shared (`CACHE-001`, `CACHE-002`).
- [ ] Caching is implemented as a decorator, not inside page models (`CACHE-005`).
- [ ] No data access or business logic in `.cshtml` (`RAZOR-002`).
- [ ] Disposables are disposed, event handlers are unsubscribed (`MEM-001`, `MEM-002`).
- [ ] Pooled buffers are returned in `finally` (`MEM-003`).
- [ ] Logging uses `[LoggerMessage]` (`OBS-001`).
- [ ] Any MAY-level optimization includes benchmark or profile evidence (`EVID-001`).
- [ ] Deviations are documented (`EVID-003`).
- [ ] New or changed hot paths have an allocation test or benchmark (`EVID-002`).

**If the PR touches a high-performance assembly:**

- [ ] The adoption ADR is approved and referenced, and the techniques used are listed in it (`HP-001`).
- [ ] The reference implementation and equivalence tests are updated (`HP-004`).
- [ ] Benchmark before/after is attached and the regression gate is green (`HP-005`, `HP-703`).
- [ ] Every `unsafe`, `Unsafe`, or `MemoryMarshal` use documents its invariant and has boundary tests (`HP-203`).
- [ ] Intrinsics are guarded with fallbacks, and the CI fallback matrix passed (`HP-103`, `HP-104`).
- [ ] No HP implementation types leak into the web layer (`HP-003`).
- [ ] Tests ran on every deployed CPU architecture (`HP-006`).
- [ ] For a GC-free hot path: the allocation and GC-count tests (7.6) pass, any no-GC region is sized from measurement and ended safely (`HP-504`, `RB-006`).

---

## 10. Standard lifecycle

- **Review** annually and on each major .NET release. Runtime improvements can make a rule obsolete (for example, `params ReadOnlySpan<T>` removes the need to avoid `params` arrays on supported targets).
- **Promotion and demotion:** a guideline that is repeatedly violated without incident is a candidate for demotion. A guideline whose violations repeatedly cause incidents is a candidate for promotion to a rule with tooling.
- **Withdrawn rules** stay in the catalogue, marked **Withdrawn**, to preserve ID history.
- **High-Performance Profile components** are reviewed at their ADR review date and on each major .NET release (HP-706). Techniques the runtime or BCL now provides natively are retired in favor of the built-in version. The profile rules themselves are reviewed with the rest of this standard.
