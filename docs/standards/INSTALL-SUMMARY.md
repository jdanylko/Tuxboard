# ASP.NET standards: install summary

- Target: C:\Projects\Tuxboard
- Date: 2026-12-16 10:17
- Mode: installed
- Copied: 28 file(s)
- Skipped (already existed, use -Force to overwrite): 0 file(s)

## Needs your attention
- Nothing.

## Next steps
1. Run `dotnet build`. On an existing codebase expect analyzer findings: set the rules to `warning` first, record the baseline (`tools/summarize-*.py`), fix or reviewed-suppress, then switch to `error`.
2. Track progress in `docs/security/SECURITY-BASELINE.md` and `docs/performance/PERFORMANCE-PLAN.md`.
3. Re-run the review skill (`aspnet-review`) on each change.
