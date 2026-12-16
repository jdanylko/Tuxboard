# ASP.NET Core Security Engineering Standard

| | |
|---|---|
| **Document ID** | ENG-STD-SEC-001 |
| **Version** | 1.0 |
| **Date** | 2026-12-15 |
| **Applies to** | ASP.NET Core Razor Pages, MVC and minimal API applications in C# on .NET 9 or later |
| **Organised on** | OWASP Top 10:2025 (one source describes the 2025 edition as a release candidate: recheck owasp.org at each review) |
| **Owner** | _(assign)_ |
| **Review cadence** | Annually, on each new OWASP Top 10 edition, and on each major .NET release |

This is the companion of [ENG-STD-PERF-001](ENG-STD-PERF-001-aspnet-performance-memory.md) and uses its format, its requirement levels and its exception process. Where this document says "see PERF-001", that document is the source.

---

## 1. Purpose and scope

The goals are:

1. Prevent the most common, most expensive security defects in an ASP.NET Core web application before they reach production.
2. Give every rule a **way to find a violation**: an analyzer, a banned API, an automated scan or test, a pipeline check, or a named review question. A rule nobody can check is a wish.
3. Keep one list for every web project, so a lesson learned on one project protects the others.

It applies to every web project that adopts it, including the plugins, libraries and extensions that project loads or builds.

**What it is not.** It is not a penetration test, a compliance certificate (PCI, HIPAA, GDPR) or a legal review. It is the engineering floor under those.

### 1.1 How to read the OWASP structure

Each rule domain below is one OWASP Top 10:2025 category, in OWASP's order. Server-side request forgery (SSRF) is part of A01 in the 2025 edition, so its rule is in ACC. Section 5 turns each category into a checklist of what to run to look for it.

### 1.2 Tracking adoption

This document states what the rules are, not how far a project has got with them. Each adopting project tracks its own adoption status (which rules are enforced, which are review only, which are not yet met, and the reviewed exceptions) in `docs/security/SECURITY-BASELINE.md`. Section 9 lists the adoption steps.

---

## 2. Normative language and enforcement codes

The key words MUST, MUST NOT, SHOULD, SHOULD NOT and MAY are used as in RFC 2119, with the deviations described in PERF-001 section 2.1.

| Code | Mechanism |
|---|---|
| **A:** _ID_ | Roslyn analyzer diagnostic (section 6) |
| **B** | Banned API (`BannedSymbols.txt`, diagnostic `RS0030`) |
| **T** | Automated test: a unit test, or a **source scan** (a convention test in your test project that reads the source and fails with the list of violations; see the examples in section 7) |
| **P** | Pipeline step (NuGet audit, package check) |
| **R** | Code review (checklist in section 10) |

Roslyn analyzers do not read Razor views (`.cshtml`): a rule about views is enforced by a source scan (T) or review, not by A or B.

---

## 3. Rule ID scheme

`<DOMAIN>-<NNN>`, for example `ACC-001`. IDs are never reused. A withdrawn rule is marked **Withdrawn** in place.

| Domain | OWASP Top 10:2025 category |
|---|---|
| ACC | A01 Broken Access Control (includes SSRF) |
| CFG | A02 Security Misconfiguration |
| SUP | A03 Software Supply Chain Failures |
| CRY | A04 Cryptographic Failures |
| INJ | A05 Injection |
| DES | A06 Insecure Design |
| AUTH | A07 Authentication Failures |
| INT | A08 Software or Data Integrity Failures |
| LOG | A09 Security Logging and Alerting Failures |
| EXC | A10 Mishandling of Exceptional Conditions |

---

## 4. Rule catalogue

### 4.1 Access control (ACC) - A01

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| ACC-001 | MUST | Every Razor Page model and controller of an authenticated area carries `[Authorize]` (or a policy), or an explicit `[AllowAnonymous]`. A page is never protected only by hiding its link. | Where authorization is per page (no folder convention), one missed attribute is an open page. | T (scan of page models and controllers) |
| ACC-002 | MUST | The set of anonymous pages in an authenticated area (typically sign-in, sign-out, password reset and not-found pages) is an explicit allowlist in the test. Adding one is a reviewed change. | Keeps "anonymous" from spreading unnoticed. | T, R |
| ACC-003 | MUST | Data that belongs to an owner (a subscriber, a project, a person) is read, changed and deleted only through a query scoped to the signed-in owner or project on the server. An id in a URL or form is never trusted on its own. | Insecure direct object reference: the commonest real-world access flaw. | T (per feature: another owner's id returns nothing), R |
| ACC-004 | MUST | Requests that change data are POST, PUT or DELETE and are anti-forgery validated (Razor Pages do this by default). `[IgnoreAntiforgeryToken]` needs a written reason beside it. | Cross-site request forgery. | T (allowlist of the pages that skip the check), A: CA3147 |
| ACC-005 | MUST | A redirect to an address that came from a request (`returnUrl`) is `LocalRedirect` or guarded by `Url.IsLocalUrl`. | Open redirect, used in phishing. | T (a sign-in redirect test), A: CA3007 |
| ACC-006 | MUST | A server-side request to an address a person supplied (link checker, page-title reader, import, webhook target) passes an address guard: public addresses only, checked at connect time and on every redirect, with a time and size cap. | SSRF: the server can reach what the visitor cannot (the database host, cloud metadata). | T (a test per feature that makes such a request), R for any new outgoing request |
| ACC-007 | MUST | A file path is built from server-chosen names. A name that came from a request goes through `Path.GetFileName`, and a resolved path is checked to stay inside its root. | Path traversal. | T (a test per file-serving feature), A: CA3003 |
| ACC-008 | SHOULD | Role and permission checks go through the project's authorization policy and handler, not inline role-name strings. | One place to change and test. | R |
| ACC-009 | MUST NOT | Cross-origin access is not opened: no `AllowAnyOrigin` together with credentials, and no CORS policy is applied until a named policy lists its origins. | A site that allows any origin lets any page read a signed-in visitor's data. | T (scan), R |
| ACC-010 | MUST | An action that changes who may do what (creating or deleting a user, changing a role, setting a password, ending a lockout) is restricted on the server to the administrator role, in the handler or by policy. Hiding the menu entry does not count: the menu only decides what is shown. | `[Authorize]` means "signed in", not "allowed". | T (a convention test that runs every page of the security area through the real authorization requirements), R |
| ACC-011 | MUST | A handler that deletes (or removes) data checks on the server that the signed-in person's role holds the Delete permission on the page's resource, for example by a permission attribute that an authorization filter evaluates (403) before the handler runs. A page only administrators may open needs nothing more. When no resource can be determined for a page, only the administrator role may go on. Hiding the button does not count. | `[Authorize]` means signed in, and the view's visibility check only decides what is shown: a delete handler on a page any signed-in user can open trusts the hidden button. | T (a convention test: every delete or remove handler is marked, is on an administrators-only page, or is on a reviewed list with its reason; a test of the filter against a real handler) |

### 4.2 Security misconfiguration (CFG) - A02

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| CFG-001 | MUST | Every response carries `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy` and `Permissions-Policy`, set by middleware registered first in the pipeline. | Cheap protection against sniffing, framing and leakage. | T (a test that also pins the order) |
| CFG-002 | SHOULD | Each site sends a `Content-Security-Policy`, report-only first, with the site's own list of script, style, image and frame sources. | The strongest defence in depth against cross-site scripting. | T |
| CFG-003 | MUST | Outside Development the site uses the exception handler, HSTS and HTTPS redirection, and the redirection is permanent (308; the framework's default 307 is temporary, so a search engine keeps the plain address). The developer exception page and detailed or sensitive-data logging are Development only. | Stops stack traces and data reaching visitors. | T (pipeline and redirect tests; a scan for sensitive-data logging) |
| CFG-004 | MUST | Authentication cookies are `HttpOnly`, `Secure` outside Development, and `SameSite` Lax or stricter. | Cookie theft and cross-site sending. | T (a cookie options test), A: CA5382, CA5383 |
| CFG-005 | MUST NOT | A connection string, encryption key, password, API key or token is in the repository, a package or a log. Production values come from the host's environment or the pipeline's locked variables. The packaging step rejects settings files. | A committed secret is a leaked secret. | P (package check), T (a scan of the committed settings files for secret-looking names) |
| CFG-006 | MUST NOT | The `Host` header, or any value a visitor sent, is used to build an absolute address that is mailed, redirected to or stored. Use the site's configured public address. | Host-header poisoning (password-reset links to an attacker's host). | T (a forgot-password test), R for other builders |
| CFG-007 | SHOULD | Test, experimental and diagnostic pages are authorized and are removed or switched off in production. | Forgotten endpoints are the usual entry point. | R |
| CFG-008 | MUST | Only `wwwroot` is served. Uploaded files cannot be executed or listed. | Uploaded script or directory listing. | R |
| CFG-009 | MUST | Public endpoints that cost money, send mail, search or accept a form are rate-limited and size-capped (search, contact, signup, forgot password, login). | Abuse, spam and cost. | T |

### 4.3 Software supply chain (SUP) - A03

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| SUP-001 | MUST | No known-vulnerable NuGet package, direct or transitive, in any project before a merge: `dotnet list package --vulnerable --include-transitive` for each `.csproj`. | A vulnerable library is a vulnerability. | P (a vulnerability audit step in the pipeline, and by hand before merges) |
| SUP-002 | MUST | npm dependencies are installed with `npm ci` from the committed `package-lock.json`, and production dependencies pass `npm audit`. | Reproducible, audited front-end packages. | P |
| SUP-003 | SHOULD | NuGet restores come from nuget.org through package source mapping; versions are explicit, never floating. | Dependency confusion and surprise upgrades. | R |
| SUP-004 | SHOULD | A script or style loaded from another site uses Subresource Integrity, or is self-hosted. | A compromised CDN would run on the site. | R |
| SUP-005 | MUST | Pipeline secrets are locked variables, and a deploy runs only from the named branch, started by hand, after approval. | A pipeline is a path to production. | T (a test of the pipeline definition), R |
| SUP-006 | MUST | A repository whose history ever held a real secret is not made public until that secret is rotated and the history purged. | History keeps what a commit removed. | R |

### 4.4 Cryptographic failures (CRY) - A04

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| CRY-001 | MUST | Sensitive fields are encrypted at rest with the project's field encryption provider (a data-protection-API based or AES-GCM provider, with a random IV or nonce per value), keyed from configuration. | A stolen database stays unreadable. | T (tests of the provider) |
| CRY-002 | MUST | Each environment has its own encryption key. The development key never reaches production. The production key is also backed up outside the host and outside the repository. | A published key protects nothing; a lost key loses the data. | R |
| CRY-003 | MUST NOT | MD5, SHA-1, DES, 3DES, ECB mode or a hand-made cipher is used for a security purpose. Passwords use the ASP.NET Identity hasher. A non-security use (an id from a name) is noted where it is. | Broken or weak algorithms. | A: CA5350, CA5351; T (scan) |
| CRY-004 | MUST | All traffic is over TLS. SQL connection strings set `Encrypt=True`. Mail is sent over TLS where the host offers it. | Eavesdropping. | R |
| CRY-005 | MUST NOT | Certificate validation is disabled (`DangerousAcceptAnyServerCertificateValidator`, a callback that returns true). A loopback-only exception for a local call is allowed and is tested. | Defeats TLS. | A: CA5359; T (scan) |
| CRY-006 | MUST | Tokens a person could guess (reset, confirmation, invitation, API) come from the Identity token providers or `RandomNumberGenerator`, never `Random`, a counter or a `Guid`. | Guessable tokens. | A: CA5394; T (scan) |
| CRY-007 | MUST NOT | Sensitive data is put in a URL or query string. | URLs reach logs, referrers and history. | R |

### 4.5 Injection (INJ) - A05

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| INJ-001 | MUST | Database access is EF Core LINQ, or raw SQL with parameters (`FromSql` with an interpolated string, or `SqlQueryRaw` with parameters). User input is never concatenated into SQL. A raw call that builds text from trusted metadata (a table name from the model) is listed as a reviewed exception. | SQL injection. | A: CA2100, EF1002; T (scan for `FromSqlRaw`/`ExecuteSqlRaw` with interpolation, with an allowlist) |
| INJ-002 | MUST | Razor output is encoded. `Html.Raw` and `HtmlString` are used only on content that went through the sanitizer or that the server itself built. Each use is in a scan allowlist with a reason. | Cross-site scripting. | T (scan of views), R |
| INJ-003 | MUST | User-supplied HTML (post bodies, comments, imports) is sanitized before it is stored or shown, with the project's HTML sanitizer. | Stored cross-site scripting. | T (sanitizer tests) |
| INJ-004 | MUST NOT | JavaScript, HTML, CSS or a mail body is built by joining user input into a string. Data for scripts goes through a serializer; mail merge values are HTML-encoded. | Script injection. | T (a mailer test for mail), R |
| INJ-005 | MUST | An upload is checked by content (for an image, by decoding it), by an extension allowlist and by size, and is stored under a server-chosen name. | A renamed executable. | T (an upload test per feature) |
| INJ-006 | MUST NOT | A process is started with a value from a request. A process is started only from a reviewed class with fixed arguments. | Command injection. | A: CA3006; T (scan) |
| INJ-007 | MUST | A regular expression run on user input has a match timeout. | A slow pattern is a denial of service. | A: SYSLIB1045 helps; R |
| INJ-008 | MUST | XML from outside is read with DTD processing prohibited. | XML external entities. | A: CA3075, CA3077 |

### 4.6 Insecure design (DES) - A06

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| DES-001 | MUST | Every new public form or endpoint lists, in its pull request, how it can be abused (spam, enumeration, cost, scraping) and the cap that answers each. | Abuse is a design problem, not a bug. | R (checklist) |
| DES-002 | MUST | Request size, upload size and list sizes are capped (Kestrel and form limits, page-size caps on every list). | Resource exhaustion. | T (PERF `DATA` cap rules), R |
| DES-003 | MUST | An account flow (login, forgot password, registration) answers the same whether the account exists, in its text and, as far as practical, in the time it takes. | Account enumeration. | T (a forgot-password test) |
| DES-004 | SHOULD | Dangerous account actions (change email or password, close the account, export all data) ask for the password or a confirmation. | A stolen session should not be enough. | R |
| DES-005 | SHOULD | Store what is needed and no more. | Data not held cannot leak. | R |
| DES-006 | MUST | A call to an outside service (an AI model, a mail provider, a payment provider) sends only the fields listed for it, never a secret or payment data, and the privacy policy names it. | Privacy and consent. | R |
| DES-007 | SHOULD | A new plugin or public feature gets a short threat-model note (assets, who can reach it, abuse cases) in its README or an ADR. | Finds design flaws before code. | R |

### 4.7 Authentication failures (AUTH) - A07

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| AUTH-001 | MUST | Sign-in counts failures and locks the account for a period (for example, 5 wrong passwords in a row lock it for 15 minutes), the right password is refused while it is locked, `LockoutEnabled` is on for every user including the seeded one, and an account stored with it off is switched on at its next sign-in attempt. A valid password-reset link ends a lockout. | Password guessing. | T (a test that runs the real Identity stack) |
| AUTH-002 | MUST | Passwords are at least 10 and at most 128 characters, with no composition rules, and are checked against a list of common passwords and against the account's own email and user name. Identity options are set explicitly, not left at the framework defaults. | The default allows 6 characters. | T (a password policy test, and a test that pins the wiring), R |
| AUTH-003 | MUST | Reset and confirmation tokens come from Identity, are single use and expire; the link is built on the site's public address (CFG-006). | Token abuse. | T |
| AUTH-004 | MUST | Sign-ins for audiences with different rights (for example administrators and subscribers) are separate schemes with separate cookies, and each cookie works only for its own area. | A subscriber must never reach the admin. | T (a cookie test per scheme, including that one scheme's cookie is refused by the other area), R |
| AUTH-005 | MUST NOT | A well-known or default credential works on a host a visitor can reach. The first administrator of a new database comes from a one-time bootstrap setting, which is removed afterwards. Seed data is for development only. | Default credentials. | R |
| AUTH-006 | SHOULD | Administrators can use a second factor. | A stolen password is not enough. | R |
| AUTH-007 | MUST | Sign-in, forgot password and registration are rate-limited (CFG-009). | Guessing and mail flooding. | T (a rate limit test) |
| AUTH-008 | SHOULD | Sign-out ends the session, and an administrator session has a bounded lifetime. | A forgotten session. | T (a cookie test) |

### 4.8 Software or data integrity failures (INT) - A08

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| INT-001 | MUST NOT | Untrusted data is deserialized with `BinaryFormatter`, `NetDataContractSerializer` or a serializer that takes the type from the data (for example Newtonsoft `TypeNameHandling` other than `None`). | Remote code execution. | A: CA2300 to CA2361 (the deserialization family); T (scan) |
| INT-002 | MUST | Where the application loads plugins, they load only from one designated folder, and only content types an administrator registered are used. | Keeps unknown code out. | By design (the application's gate), R |
| INT-003 | MUST | A release is built by the pipeline from a named branch. Nobody uploads a hand-built package to production. | A build that cannot be traced cannot be trusted. | P, T |
| INT-004 | MUST | A webhook (for example from a payment provider) verifies its signature before acting and is safe to receive twice. | A forged call could change a plan. | T |
| INT-005 | MUST | An imported file (Excel, RSS, backup) is checked by type and size before it is parsed, and macro-enabled formats are refused. | Hostile files. | R |

### 4.9 Security logging and alerting failures (LOG) - A09

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| LOG-001 | MUST | These events are recorded with who, what and when: sign-in success and failure, lockout, password reset requested, role or permission change, plan or billing change, account closure, data export. | An incident cannot be reconstructed without them. | T |
| LOG-002 | MUST NOT | A secret, token, password, reset link, payment detail or private document text is logged or put in a notice. | Logs are read by more people than the database. | T (a test that pins each known case), R |
| LOG-003 | MUST | Log messages are source-generated (`[LoggerMessage]`) and carry user input only as parameters, never joined into the message. | Log forging. | T (the PERF-001 logging rule) |
| LOG-004 | MUST | A failure the administrator must act on (mail that did not send, an import that failed) becomes a notice, with a cap so a flood cannot hide it. | A failure nobody sees is never fixed. | T |
| LOG-005 | SHOULD | A burst of failed sign-ins or of probes for other systems' pages raises an alert. | Detects an attack in progress. | R |
| LOG-006 | MUST | Logs are kept for a bounded time and are not reachable from the web. | Privacy and exposure. | R |

### 4.10 Mishandling of exceptional conditions (EXC) - A10

| ID | Level | Rule | Why | Enforcement |
|---|---|---|---|---|
| EXC-001 | MUST | A visitor sees a generic error page. A stack trace or exception message is shown only in Development or to an authorized administrator. | Errors leak internals. | T (a test that the handler is registered and that no detail reaches the page) |
| EXC-002 | MUST | A security check that fails or throws fails closed: access is denied, input is rejected, content is removed. | An error must not open a door. | T, R |
| EXC-003 | MUST NOT | A broad `catch` swallows an exception without logging it or rethrowing. | Hidden failures. | A: CA1031 (suggestion), R |
| EXC-004 | MUST | Every call outside the process (HTTP, mail, payment, AI) has a timeout, a bounded retry and a defined failure result; a failure leaves no half-done change. | Hangs and partial writes. | T (a test per client) |
| EXC-005 | MUST | A missing or invalid id returns 404 (or a validation message), never a 500. | Errors reveal what exists, and 500s hide real faults. | T (a not-found test per area) |
| EXC-006 | MUST | Disposable resources are released on every path (`using`, `await using`). | Leaks become outages. | A: CA2000 |

---

## 5. How to find the issues: a check for each OWASP category

Run these in order for a review of a project. Each one names what it finds and what a hit means. The source scans are written to search the project's own sources; run them on every project of the solution, including plugins and product or site branches.

| Category | What to run | A hit means |
|---|---|---|
| **A01 Access control** | The page-model scan of ACC-001: every `*.cshtml.cs` under an authenticated area has `[Authorize]` or `[AllowAnonymous]`. Search `IgnoreAntiforgeryToken`, `AllowAnonymous`, `AllowAnyOrigin`, `UseCors`. Search for services that take an id without an owner or project: `GetAsync(id)` with no scope argument. | A page with neither attribute is open to everyone. An ignored token or anonymous page needs a written reason. An unscoped id lookup is an IDOR candidate. |
| **A02 Misconfiguration** | Request the site and read the headers (`curl -I`); run the security headers test. Search committed settings for `Key`, `Secret`, `Password`, `ConnectionString`. Check `UseDeveloperExceptionPage` is inside the Development branch. | A missing header, a value in a committed file, or a developer page in production. |
| **A03 Supply chain** | The vulnerability audit (`dotnet list package --vulnerable --include-transitive` for each project); `npm audit --omit=dev` in each project with a `package.json`; check lock files are committed; list `PackageReference` with floating versions (`*`, ranges). | A vulnerable or floating package. |
| **A04 Cryptography** | Search `MD5`, `SHA1`, `DES`, `ECB`, `new Random(`, `ServerCertificateCustomValidationCallback`, `Encrypt=False`, `http://` in settings. Compare the production key's source with the development key (never print either). | A weak algorithm, a disabled check, or a shared key. |
| **A05 Injection** | Search `FromSqlRaw`, `ExecuteSqlRaw`, `SqlQueryRaw` for interpolation or `+`; search views for `Html.Raw` and `HtmlString`; search `Process.Start`; search `new Regex(` without a timeout; search `XmlDocument`, `XmlReader` settings. | A string built from input that reaches a database, a page, a process, a pattern or a parser. |
| **A06 Design** | Walk the pull-request abuse-case question (DES-001) for each public endpoint; check caps on lists, uploads and requests; check the account flows answer alike. | An endpoint with no cap, or an answer that reveals an account. |
| **A07 Authentication** | Read the sign-in call for `lockoutOnFailure`; read the Identity options (`AddIdentity`, `Configure<IdentityOptions>`); check the seed data and bootstrap; check rate limits on sign-in, reset and registration. | No lockout, the default 6-character password, a default account, or an unthrottled sign-in. |
| **A08 Integrity** | Search `BinaryFormatter`, `TypeNameHandling`, `NetDataContract`; read the webhook handlers for a signature check; read the pipeline's deploy condition. | Unsafe deserialization, an unsigned webhook, or a deploy that is not limited to its branch. |
| **A09 Logging** | Search log calls and notices for `password`, `token`, `code=`, `secret`, `ResetPasswordUrl`; check the security events of LOG-001 are written. | A secret in a log, or a missing event. |
| **A10 Exceptions** | Search `catch {` and `catch (Exception)` with an empty or silent body; check `/Error` shows no detail; call a page with an unknown id and expect 404; check outside calls have timeouts. | A swallowed error, a leak, a 500 where a 404 belongs, or a call with no timeout. |

A running site can also be tested from outside with the OWASP ZAP baseline scan against a development or staging copy. It is an extra, not a replacement for the checks above, and it must never be pointed at a site the owner does not run.

---

## 6. Build configuration

The security analyzers run in **every build**. The installer places the configuration in your repository:

- `security.globalconfig` (repository root) lists the rules with their severity. Load it for every project (for example from `Directory.Build.props`).
- `docs/security/analyzers.security.props` turns the always-on rules on for a baseline run (below).
- `tools/summarize-security.py` summarizes a baseline build log by rule and project.

While a project adopts the standard, findings are shown as warnings so they do not fail the build; the target is that **every rule is an error** (section 9). A finding is fixed, or suppressed at the code with a reviewed justification; a rule is never lowered or relaxed in a project (`WarningsNotAsErrors`, `NoWarn`, another config). A convention test SHOULD fail if a rule is not an error or anything relaxes one.

### 6.1 Analyzer diagnostics

`security.globalconfig` lists 52 rules, in four groups:

| Group | Rules |
|---|---|
| Injection, files and addresses (INJ, ACC) | CA2100, CA3001, CA3002, CA3003, CA3004, CA3006, CA3007, CA3008, CA3009, CA3011, CA3012, CA3075, CA3076, CA3077, CA3147, EF1002 |
| Cryptography, transport and cookies (CRY, CFG) | CA5350, CA5351, CA5359, CA5364, CA5373, CA5379, CA5382, CA5383, CA5385, CA5386, CA5387, CA5388, CA5391, CA5394, CA5397, CA5398, CA5401, CA5402 |
| Unsafe deserialization (INT-001) | CA2300, CA2301, CA2302, CA2305, CA2310, CA2311, CA2312, CA2315, CA2321, CA2322, CA2326, CA2327, CA2328, CA2329, CA2330, CA2350, CA2351, CA2361 |
| Baseline run only | CA1031 (EXC-003, broad `catch`): reported only by the baseline run, for review rather than as a build error |

**Every ID was checked against the analyzers the SDK actually ships** (.NET SDK 10.0.403, `Microsoft.CodeAnalysis.NetAnalyzers`; EF1002 against EF Core's own analyzer package), because a rule ID that does not exist is silently ignored and a clean build would then prove nothing. Seven IDs named from memory do not exist in that SDK: CA3061, CA5358, CA5390, CA5399, CA5400, CA5403 and CA2362 (and SYSLIB0011 is a compiler obsolete-warning, not an analyzer). They are not used; the rules they stood for are held by source scans. **Recheck the IDs when the SDK is upgraded.**

A reviewed finding is suppressed **at the code**, with the reason beside it, so the rest stay visible: `[SuppressMessage("Security", "CA...", Justification = "...")]`. Record each one in `docs/security/SECURITY-BASELINE.md`.

Take the baseline (every project, from scratch, the always-on rules plus CA1031):

```powershell
dotnet build <YourSolution>.sln -c Debug --no-incremental -p:TreatWarningsAsErrors=false "-p:CustomBeforeDirectoryBuildProps=$PWD\docs\security\analyzers.security.props" -nologo -v:q -clp:NoSummary > security.log
python tools/summarize-security.py security.log
```

### 6.2 Banned APIs (optional)

`BannedSymbols.txt` (diagnostic RS0030) needs the `Microsoft.CodeAnalysis.BannedApiAnalyzers` package added to every project, which is a new dependency in the whole solution. It is optional: the same patterns (`BinaryFormatter`, `TypeNameHandling`, `Process.Start`, MD5 / SHA-1 / DES creation, `Random`, a disabled certificate check, raw SQL and `UseCors`) can be held by the source scans of section 7, which also cover views. Add the package if you want the build, and not only the tests, to refuse them. The entries would be:

```text
T:System.Runtime.Serialization.Formatters.Binary.BinaryFormatter;never deserialize untrusted data with this (INT-001)
M:System.Security.Cryptography.MD5.Create;use SHA-256 or the Identity hasher (CRY-003)
M:System.Security.Cryptography.SHA1.Create;use SHA-256 or the Identity hasher (CRY-003)
P:System.Net.Http.HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;never disable certificate checks (CRY-005)
```

---

## 7. Automated verification examples

Rules about the shape of the source are held by source scans (convention tests): they read the project's sources, fail with the list of places, and include a check that the scan found sources at all, so they cannot pass on nothing. Each scan pins what the project looks like today, so it fails on the next change that makes it worse, and a reviewed exception is a visible edit to a list in the test. Prove each scan able to fail by planting one violation of its kind (an admin page with no attribute, an `Html.Raw`, a raw SQL call with a concatenation, a `UseCors`, `Process.Start`, `MD5.Create`, `new Random`, an `[IgnoreAntiforgeryToken]`) and seeing exactly that scan fail. The two examples below show the pattern; the helper methods (`AdminPageModels`, `ViewLines`, the allowlists) belong to your convention test class.

```csharp
// ACC-001 / ACC-002: every admin page model is authorized, or is one of the sign-in pages.
[Fact]
public void ACC001_EveryAdminPageIsAuthorizedOrAnExplicitSignInPage()
{
    string[] anonymous = ["Login", "Logout", "ForgotPassword", "ForgotPasswordConfirmation", "ResetPassword", "ResetPasswordConfirmation", "NotFound"];

    var open = AdminPageModels()                       // every *.cshtml.cs under Areas/Admin/Pages
        .Where(p => !HasAttributeOnThePageModelClass(p.Text, "Authorize"))   // the class that derives from PageModel, not a helper class above it
        .Where(p => !anonymous.Contains(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(p.File))))
        .Select(p => p.File)
        .ToList();

    Assert.True(open.Count == 0, "add [Authorize] (or a reviewed [AllowAnonymous] and the allowlist): " + string.Join(", ", open));
}

// INJ-002: Html.Raw only where a reason is recorded.
[Fact]
public void INJ002_HtmlRawIsUsedOnlyWhereItIsAllowListed()
{
    var found = ViewLines().Where(l => l.Text.Contains("Html.Raw")).Select(l => $"{l.File}:{l.Line}").ToList();
    var unlisted = found.Where(f => !HtmlRawAllowList.Any(f.StartsWith)).ToList();

    Assert.True(unlisted.Count == 0, "sanitize the content and add the view to the allowlist with the reason: " + string.Join(", ", unlisted));
}
```

Behavioural rules are ordinary tests that arrange another owner's data and expect nothing back (ACC-003), a failed sign-in that counts toward a lockout (AUTH-001), and an unknown id that returns 404 (EXC-005).

---

## 8. Exceptions and deviations

Use the process and the ADR template of PERF-001 section 8, with two additions for security:

- The ADR names the **risk accepted** and **who accepted it** (the owner), not only the reason.
- It carries an **expiry date** (at most one year). An exception that has expired is a finding.

A reviewed false positive (for example, a helper building a table name from EF metadata, or SHA-1 used to derive an id from a name) is recorded where the code is, with a one-line reason in a suppression, and listed in the scan's allowlist.

---

## 9. Adoption steps

Adopt the standard in stages, so the build stays green while the backlog shrinks. Record the result of each stage in `docs/security/SECURITY-BASELINE.md`.

1. **Review and assign.** The owner reviews the rules, assigns the document owner, and records any rule that does not apply to the project as an exception (section 8).
2. **Warnings and baseline.** Add `security.globalconfig` with the rules as warnings that cannot fail the build. Take the baseline (section 6.1) and record every finding by rule and project. Review each finding: fix it, or suppress it at the code with a justification.
3. **Convention tests.** Add the source scans of section 7 for the rules that are about the shape of the source (ACC-001, ACC-002, ACC-004, ACC-009, INJ-001, INJ-002, INT-001, INJ-006, CRY-003, CRY-005, CRY-006, CFG-005, and a test that the analyzer config and the build setting agree). Prove each can fail. Add behavioural tests for the remaining T rules as the features they cover are changed.
4. **Warnings to errors.** Raise each analyzer rule to `severity = error` once its project has no finding left, then fail the build on any rule that is lowered or relaxed.
5. **Exceptions.** Handle each rule the project cannot meet yet as a dated, owned exception with an expiry (section 8), and work the backlog down by the order of risk. Rules that only a person can check (R) are tracked through the pull request checklist.

---

## 10. Pull request checklist

- [ ] New or changed page: `[Authorize]` (or a reviewed `[AllowAnonymous]`), owner or project scoping on every query, anti-forgery intact (ACC-001, ACC-003, ACC-004).
- [ ] No request value reaches SQL, HTML, a file path, a process, a redirect or an outgoing address without the rule for it (INJ, ACC-005, ACC-006, ACC-007).
- [ ] New public endpoint or form: its abuse cases and caps are written down (DES-001, CFG-009).
- [ ] No secret in code, settings, logs or notices; no token in a URL (CFG-005, LOG-002, CRY-007).
- [ ] New dependency: vulnerability audit run; the package is needed and maintained (SUP-001, SUP-002).
- [ ] Outside calls have timeouts and a defined failure; errors fail closed and show no detail (EXC-001, EXC-002, EXC-004).
- [ ] A new account flow answers the same for every visitor (DES-003, AUTH-003).
- [ ] Security events for the change are logged (LOG-001).
- [ ] A deviation has an ADR with the risk, the owner's name and an expiry date (section 8).

---

## 11. Standard lifecycle

- Adoption follows the steps of section 9: review by the owner, warnings and a baseline, convention tests, then every analyzer rule of section 6.1 raised to an error once its project is clean.
- A rule is added when a real finding shows a gap, with the finding (and its date) as the reason. A rule is never silently loosened: an exception is an ADR.
- Recheck the OWASP list and the .NET analyzer IDs at each review.
