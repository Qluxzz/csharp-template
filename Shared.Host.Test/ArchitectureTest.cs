using System.Reflection;
using System.Text.Json.Serialization;
using Shared.Domain;
using StronglyTypedIds;

namespace Shared.Host.Test;

/// <summary>
/// Architecture tests enforce rules about the shape of the code that the compiler can't, by
/// inspecting the compiled types with reflection. Each one turns a convention from README.md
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

    private static IEnumerable<Type> ProductionTypes() =>
        _domainAssembly.GetExportedTypes().Concat(_hostAssembly.GetExportedTypes());

    [Fact]
    public void ReflectionFindsTheTypesTheRulesAreCheckedAgainst()
    {
        // Without this, a refactor that makes the queries below find nothing would let every
        // other test in this class pass vacuously.
        Assert.Contains(typeof(ExampleId), StronglyTypedIds());
        Assert.Contains(typeof(Auth0Id), ParsedTypes());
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
        // can end up in a body later, so every parsed domain type needs one. See "Custom parsed
        // types" in README.md.
        var violations = ParsedTypes()
            .Where(t => t.GetCustomAttribute<JsonConverterAttribute>() is null)
            .Select(t => t.FullName);

        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionTypesHaveNoPublicSettersOrInitAccessors()
    {
        // See "Public Setters considered harmful" in README.md. A public `init` accessor counts
        // too: a positional record generates one per parameter, and `with` uses them to make a
        // changed copy without running the constructor.
        var violations = ProductionTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => $"{p.DeclaringType?.FullName}.{p.Name}");

        Assert.Empty(violations);
    }
}
