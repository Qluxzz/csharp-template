# Architecture tests

Each file in this folder enforces one rule from [docs/CSHARP.md](../../docs/CSHARP.md) by
inspecting the compiled types with reflection. A rule keeps its reflection query next to the test.

`ArchitectureAssemblies.cs` locates the code being inspected (`Domain`, `Host`, `App`).
`ArchitectureQuery.Required` runs a selector and throws when it matches nothing, so a rule can't
pass without checking anything.

## Adding a rule

1. Add a file named after the rule, for example `ProductionTypesHaveNoPublicFields.cs`, with a
   public class of the same name.
2. Add the selector as an `internal static` method in that file, wrapped in
   `ArchitectureQuery.Required` with a short description:

   ```csharp
   internal static IEnumerable<Type> ProductionTypes() =>
       ArchitectureQuery.Required(
           "production types",
           () =>
               ArchitectureAssemblies
                   .Domain.GetExportedTypes()
                   .Concat(ArchitectureAssemblies.Host.GetExportedTypes())
       );
   ```

3. Add one `[Fact] public void IsEnforced()` (with `using System.Reflection;` for the binding
   flags). Collect every violation, assert there are none, and name the fix and its docs section
   in the failure message:

   ```csharp
   var violations = ProductionTypes()
       .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Instance))
       .Select(f => $"{f.DeclaringType?.FullName}.{f.Name}")
       .ToList();

   Assert.True(
       violations.Count == 0,
       $"Public fields found — see docs/CSHARP.md: {string.Join(", ", violations)}"
   );
   ```

4. Add the rule to the architecture-test list in [AGENTS.md](../../AGENTS.md).

While iterating, run
`dotnet test --filter-class Shared.Host.Test.Architecture.<RuleName>`. Before finishing, run
`dotnet tool run csharpier check .`, `dotnet build`, and `dotnet test` from the repo root.
