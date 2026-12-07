using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Shared.Domain;
using StronglyTypedIds;

namespace Shared.Host.Test;

/// <summary>
/// Architecture tests enforce rules about the shape of the code that the compiler can't, by
/// inspecting the compiled types with reflection. Each one turns a convention from docs/CSHARP.md
/// into a failing test, so a new type that breaks it is caught in CI instead of in review.
/// </summary>
public class ArchitectureTest
{
    private static readonly Assembly _domainAssembly = typeof(ExampleId).Assembly;

    private static readonly Assembly _hostAssembly = typeof(SharedHost).Assembly;

    private static IEnumerable<Type> StronglyTypedIds() =>
        _domainAssembly
            .GetTypes()
            .Where(t => t.GetCustomAttribute<StronglyTypedIdAttribute>() is not null);

    private static IEnumerable<Type> ParsedTypes() =>
        _domainAssembly
            .GetExportedTypes()
            .Where(t =>
                !t.IsInterface
                && t.GetInterfaces()
                    .Any(i =>
                        i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IParsable<>)
                    )
            );

    private static IEnumerable<Type> DomainTypes() => _domainAssembly.GetExportedTypes();

    private static IEnumerable<Type> ProductionTypes() =>
        DomainTypes().Concat(_hostAssembly.GetExportedTypes());

    private static bool IsInitOnly(MethodInfo setMethod) =>
        setMethod.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

    [Fact]
    public void ReflectionFindsTheTypesTheRulesAreCheckedAgainst()
    {
        // Without this, a refactor that makes the queries below find nothing would let every
        // other test in this class pass vacuously.
        Assert.Contains(typeof(ExampleId), StronglyTypedIds());
        Assert.Contains(typeof(Auth0Id), ParsedTypes());
        Assert.Contains(typeof(Auth0Id), DomainTypes());
        Assert.Contains(typeof(BearerTokenSettings), ProductionTypes());
    }

    [Fact]
    public void StronglyTypedIdsCanBeMappedByTheEntityFrameworkValueConverter()
    {
        // The ValueConverterSelector in README.md finds ids by their [StronglyTypedId] attribute
        // and builds the conversion from a private Value property and a private Guid constructor.
        var violations = StronglyTypedIds()
            .Where(t =>
                t.GetProperty("Value", BindingFlags.NonPublic | BindingFlags.Instance)?.PropertyType
                    != typeof(Guid)
                || t.GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(Guid)])
                    is null
            )
            .Select(t => t.FullName);

        Assert.Empty(violations);
    }

    [Fact]
    public void ParsedDomainTypesDeclareAJsonConverter()
    {
        // IParsable<T> covers route and query binding, but System.Text.Json ignores it: without a
        // converter, a parsed type is written to a response body as {} with no error, and a
        // request body carrying the string is rejected. A type that is only a route value today
        // can end up in a body later, so every parsed domain type needs one. See "Parse, don't
        // validate: custom parsed types" in docs/CSHARP.md.
        var violations = ParsedTypes()
            .Where(t => t.GetCustomAttribute<JsonConverterAttribute>() is null)
            .Select(t => t.FullName);

        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionTypesHaveNoPublicSetters()
    {
        // See "Public Setters considered harmful" in docs/CSHARP.md. Public mutable setters break
        // immutability and record value equality across both domain and host types. Replace with
        // get-only properties (in Shared.Domain) or init/positional records (for host DTOs).
        var violations = ProductionTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.SetMethod is { IsPublic: true } setMethod && !IsInitOnly(setMethod))
            .Select(p => $"{p.DeclaringType?.FullName}.{p.Name}")
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"Public setters found (use get-only properties in Shared.Domain, or init/positional records for host DTOs — see docs/CSHARP.md): {string.Join(", ", violations)}"
        );
    }

    [Fact]
    public void DomainTypesHaveNoPublicInitAccessors()
    {
        // See "Public Setters considered harmful" in docs/CSHARP.md. A positional record generates
        // public `init` accessors, letting `with { ... }` make a changed copy that skips the
        // constructor and its invariants. Keep domain types get-only with explicit constructors;
        // positional records / `init` accessors are allowed for host/API DTOs.
        var violations = DomainTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.SetMethod is { IsPublic: true } setMethod && IsInitOnly(setMethod))
            .Select(p => $"{p.DeclaringType?.FullName}.{p.Name}")
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"Public init accessors found on domain types (declare get-only properties assigned in an explicit constructor — see docs/CSHARP.md): {string.Join(", ", violations)}"
        );
    }
}
