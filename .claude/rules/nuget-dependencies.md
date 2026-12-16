---
paths:
  - "**/*.csproj"
  - "**/Directory.Build.props"
  - "**/Directory.Packages.props"
  - "**/package.json"
---

## NuGet and npm vulnerability policy

Run before merging any branch, and before ANY push:
```bash
dotnet list package --vulnerable --include-transitive
```

**npm packages:** the same check applies to frontend packages. In each folder with a `package.json` and `package-lock.json`, run `npm audit --package-lock-only` (reads the lockfile; no install needed). Fix with `npm audit fix` (read the diff; never delete `package-lock.json`), or `npm audit fix --force` only after checking which major version it jumps to. A finding that cannot be fixed yet is recorded with the reason (and whether it is build-time only, since nothing under `node_modules` is served).

**Gotchas:**
- Run against a whole `.sln` this can fail outright if one project (e.g. an SSDT `.sqlproj`) breaks restore before the vulnerability table prints. In that case check each `.csproj` individually.
- Projects not in the solution (templates, samples, tools) are not covered by the solution restore or CI audit; audit them by hand whenever packages move, and keep their direct package overrides in line with the main projects'.
- A transitive vulnerability is fixed by adding a direct `PackageReference` to the patched version in the project that pulls it in (a direct reference wins over the transitive one).
- Do not trust a GHSA advisory page's "Patched version" column at face value; cross-check the affected range at `api.nuget.org/v3/vulnerabilities`. A package can have no released version that clears an audit if its "patched" version was never shipped for your target framework.
- NuGet audit warnings (NU1902/NU1903 etc.) are not compiler diagnostics, so `TreatWarningsAsErrors` does not escalate them by itself; watch the restore output.
