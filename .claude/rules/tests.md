---
paths:
  - "**/*Tests*/**"
  - "**/*.Tests.csproj"
---

## Testing

Use **MSTest** (or xUnit) with **Moq** (or NSubstitute); collect coverage with `coverlet.collector`.

- **Philosophy:** test non-trivial algorithms and complex domain logic, not blanket coverage. Why: trivial tests cost maintenance and prove nothing. Mock data-layer dependencies so tests need no database; where behavior depends on EF, use a real `DbContext` on the EF InMemory provider (or SQLite in-memory) rather than mocking `DbSet`.
- **Run tests in parallel.**
  - MSTest: add `[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]` (e.g. in `MSTestSettings.cs`) to every test project. xUnit parallelizes by test collection by default; keep shared state out of collections.
  - **A test that reads or changes process-wide state** (the whole temp folder, a static setting, an environment variable, the current culture) **is marked `[DoNotParallelize]`** (MSTest) or placed in a non-parallel collection (xUnit). A test that fails only in a full run and passes alone is the sign of a missing one.
  - Give each test its own folder (`Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())`), port (`TcpListener` on port 0) and data rather than a shared one.
- **Test middleware through a real server:** a `WebApplication` on `http://127.0.0.1:0`, an `HttpClient`, and the middleware's own `Use...` extension as the app calls it. A minimal host routes first unless the test calls `UseRouting()` itself, so call it where the app does: a middleware that re-runs the request (status-code pages, the exception handler) otherwise finds no endpoint.
- **Pin the order of the middleware pipeline** with a test that reads it from the startup code, so a new middleware has to be added to the expected list on purpose.
- **Name test projects `<Project>.Tests`** (e.g. `MyApp.Services.Tests` for `MyApp.Services`), one per production project.
