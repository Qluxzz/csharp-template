using System.Reflection;
using System.Runtime.CompilerServices;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Domain types do not get positional-record init accessors, so `with` cannot bypass their
/// constructor invariants.
/// </summary>
public class DomainTypesHaveNoPublicInitAccessors
{
    internal static IEnumerable<Type> DomainTypes() =>
        ArchitectureQuery.Required("domain types", () =>
            ArchitectureAssemblies.Domain.GetExportedTypes()
        );

    [Fact]
    public void IsEnforced()
    {
        // See "Public Setters considered harmful" in docs/CSHARP.md. A positional record generates
        // public `init` accessors, letting `with { ... }` make a changed copy that skips the
        // constructor and its invariants. Keep domain types get-only with explicit constructors;
        // positional records / `init` accessors are allowed for host/API DTOs.
        var violations = DomainTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p =>
                p.SetMethod is { IsPublic: true } setMethod
                && setMethod
                    .ReturnParameter.GetRequiredCustomModifiers()
                    .Contains(typeof(IsExternalInit))
            )
            .Select(p => $"{p.DeclaringType?.FullName}.{p.Name}")
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"Public init accessors found on domain types (declare get-only properties assigned in an explicit constructor — see docs/CSHARP.md): {string.Join(", ", violations)}"
        );
    }
}
