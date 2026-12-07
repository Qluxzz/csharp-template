using System.Reflection;
using System.Runtime.CompilerServices;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Production types stay immutable: no public mutable setters across domain or host types.
/// </summary>
public class ProductionTypesHaveNoPublicSetters
{
    internal static IEnumerable<Type> ProductionTypes() =>
        ArchitectureQuery.Required("production types", () =>
            ArchitectureAssemblies
                .Domain.GetExportedTypes()
                .Concat(ArchitectureAssemblies.Host.GetExportedTypes())
        );

    [Fact]
    public void IsEnforced()
    {
        // See "Public Setters considered harmful" in docs/CSHARP.md. Public mutable setters break
        // immutability and record value equality across both domain and host types. Replace with
        // get-only properties (in Shared.Domain) or init/positional records (for host DTOs).
        var violations = ProductionTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p =>
                p.SetMethod is { IsPublic: true } setMethod
                && !setMethod
                    .ReturnParameter.GetRequiredCustomModifiers()
                    .Contains(typeof(IsExternalInit))
            )
            .Select(p => $"{p.DeclaringType?.FullName}.{p.Name}")
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"Public setters found (use get-only properties in Shared.Domain, or init/positional records for host DTOs — see docs/CSHARP.md): {string.Join(", ", violations)}"
        );
    }
}
