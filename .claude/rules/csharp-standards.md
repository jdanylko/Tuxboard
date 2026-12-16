---
paths:
  - "**/*.cs"
---

## C#/.NET Coding Standards

Applies to new code and anything touched going forward, not a mandate to retroactively rewrite existing code.

- **Use primary constructors when available.** Extend the newer style rather than the older constructor-plus-field pattern; less boilerplate, one place for dependencies.
- **Avoid cyclomatic complexity above 1; favor pattern matching over `if`/`else` chains.** Branches that grow with each case are the main source of untested paths.
- **Use pattern matching instead of `switch` statements.** Write a `switch` expression, or `is` / property / relational / list patterns, not a `switch` statement with `case`/`break`. A `switch` statement is acceptable only when its branches are statements that cannot be written as an expression (say why in a comment).
- **Use target-typed `new`.** When the declaration already names the type, write `new()`: `private readonly List<Item> _items = new();`, `Settings settings = new(path);`. `var x = new Foo()` stays as is. Roslyn rule IDE0090; enable it in `.editorconfig` as a suggestion. To run the pass: `dotnet format style MyApp.sln --diagnostics IDE0090 --severity info --exclude "**/Migrations/**"` (it finds nothing without the `.editorconfig` setting).
- **Develop on LTS versions of .NET only.** Do not move a project, package or CI image to an STS release; a package whose newest version needs an STS runtime stays on its last LTS-compatible version. Pin the SDK in `global.json` (e.g. `"version": "10.0.100"`, `"rollForward": "latestFeature"`, no prerelease) so a machine with a newer SDK does not build the solution with it. Consider a test that fails if the pin is removed.
- **Read configuration through one typed settings class, not strings of your own.** Define the keys as constants and expose each setting as a typed property (with its default and a clear error naming the setting when the value is wrong) in one place, e.g. `configuration.MyApp().SomeKey` instead of `configuration["AppSettings:SomeKey"]`. Why: one place names, types and validates each key, and typos cannot hide at the call sites. A feature's own section is a settings class in its own project.
- **Remove unused `using` directives.** Roslyn diagnostic IDE0005, not a compiler warning, so `TreatWarningsAsErrors` does not catch it. On-review standard, not a build gate (unless you enforce it with `EnforceCodeStyleInBuild`).
- **Use established C# design patterns** rather than ad hoc structures. Which pattern for which problem: `design-patterns.md`.
- **Warnings are treated as errors.** Set `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in `Directory.Build.props` for every project. This escalates compiler diagnostics (CS####); NuGet warnings (NU####) are not compiler diagnostics and need their own handling (see `nuget-dependencies.md`).
