---
paths:
  - "**/Migrations/**"
  - "**/*.sql"
  - "**/*DbContext*.cs"
---

## Database and EF Core migrations

- **Schema changes go through EF Core migrations** (`Add-Migration` / `Update-Database`, or `dotnet ef`). Do not hand-edit the database or a generated migration's snapshot. Why: the migration history is the record of the schema.
- **Adopting migrations on an existing database:** create a baseline migration that reflects the schema as it already exists, and mark it as already applied in `__EFMigrationsHistory` instead of running it (it would try to `CREATE TABLE` over existing tables). Real changes then go through normal migrations against that baseline.
- **The migrations assembly decides where migration files land,** not which project calls `UseSqlServer`. Set it explicitly per context: `UseSqlServer(connectionString, b => b.MigrationsAssembly("MyApp.Web"))`.
- **One migrations folder per DbContext.** With several contexts always pass `-Context` (and `--project` / `--startup-project` for the CLI).
- **`Microsoft.EntityFrameworkCore.Design` must be referenced** by both the `--project` and `--startup-project` for `dotnet ef` to work.

Commands (Package Manager Console: set Default Project to the migrations assembly):
```powershell
Add-Migration YourMigrationName -Context MyAppDbContext
Update-Database -Context MyAppDbContext
```
```bash
dotnet ef migrations add YourMigrationName --project MyApp.Web --startup-project MyApp.Web --context MyAppDbContext
dotnet ef database update --project MyApp.Web --startup-project MyApp.Web --context MyAppDbContext
```
Docs: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/

**Scaffold a DbContext from an existing schema:**
```powershell
Scaffold-DbContext "<connection string>" Microsoft.EntityFrameworkCore.SqlServer -OutputDir EfModels -ContextDir EfContext -Context MyContext -Schema myschema -Force -DataAnnotations
```
Never commit a real connection string or credentials; use a placeholder or user secrets.

**Hand-authored `.sql` scripts** (for changes no EF-mapped entity owns):
- Make them idempotent (guard with `IF NOT EXISTS` / `IF ... IS NULL`) so a second run is safe.
- If a host can only run one script on deploy, keep one aggregate deploy script and append each new script to it unchanged, in run order; consider a test that fails when a script is missing from it or was edited since.
- A script that copies rows between databases is a tool, not a migration: it only reads, is run in the source database and prints an INSERT script for the target. Its output holds real values (password hashes, secrets): run it, delete it, never commit it. A value the application encrypts is copied as ciphertext and only reads back where the encryption key is the same.
