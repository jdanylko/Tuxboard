---
paths:
  - "**/*.cs"
  - "**/*.cshtml"
---

## Performance and security standards (every web project)

Two standards apply to all C# and Razor code in every web project. Read the rule when one is in question; this is the short form.

- **Performance and memory:** `docs/standards/ENG-STD-PERF-001-aspnet-performance-memory.md`
- **Security:** `docs/standards/ENG-STD-SEC-001-aspnet-security.md` (OWASP Top 10:2025; rule IDs ACC, CFG, SUP, CRY, INJ, DES, AUTH, INT, LOG, EXC)

Analyzer severities live in `security.globalconfig` and `performance.globalconfig`, loaded by `Directory.Build.props`.

**When writing or changing code**
- A new admin page gets `[Authorize]` on its page model, and its data is scoped to the signed-in owner or project on the server (ACC-001, ACC-003). Never trust an id from the URL alone.
- Never put user input into SQL, HTML, a file path, a process, a redirect or an outgoing request without the rule for it: parameters, a sanitizer, `Html.Raw` only on sanitized content, `LocalRedirect`, an address guard (INJ, ACC-005 to ACC-007).
- No secret in code, settings, logs or notices; no token in a URL; build mailed addresses on the site's configured public address, not the Host header (CFG-005, CFG-006, LOG-002).
- A new public form or endpoint: write down how it can be abused and add the cap or rate limit (DES-001, CFG-009).
- Outside calls get a timeout and a defined failure; a security check that fails must fail closed (EXC-002, EXC-004).
- A reviewed exception to a rule is recorded where the code is, with the reason (SEC-001 section 8).

**Enforcement**
- Security and performance analyzers are errors in the build. A finding in your change fails the build: fix it, or after review suppress it at the code with `[SuppressMessage(..., Justification = "...")]`.
- Never lower or relax a rule in a project (`WarningsNotAsErrors`, `NoWarn`, another `.editorconfig`); an exception is recorded as a decision (SEC-001 section 8). Consider tests that fail if a project does.
- The performance analyzers are not loaded for test projects.
- Do not claim a security rule is enforced unless the standard's status column says so.
- `dotnet format analyzers <project> --diagnostics <ID> --severity info` fixes many performance findings; read the diff.
