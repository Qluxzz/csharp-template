using System.Reflection;
using System.Text.Json.Serialization;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Parsed types rely on a JsonConverter for request and response bodies, not just on IParsable.
/// </summary>
public class ParsedDomainTypesDeclareAJsonConverter
{
    internal static IEnumerable<Type> ParsedTypes() =>
        ArchitectureQuery.Required("parsed domain types", () =>
            ArchitectureAssemblies
                .Domain.GetExportedTypes()
                .Where(t =>
                    !t.IsInterface
                    && t.GetInterfaces()
                        .Any(i =>
                            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IParsable<>)
                        )
                )
        );

    [Fact]
    public void IsEnforced()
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
}
