using System.Reflection;
using StronglyTypedIds;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Every id the EF Core value converter selector picks up needs the shape it reflects over.
/// </summary>
public class StronglyTypedIdsCanBeMappedByTheEntityFrameworkValueConverter
{
    internal static IEnumerable<Type> StronglyTypedIds() =>
        ArchitectureQuery.Required("strongly typed IDs", () =>
            ArchitectureAssemblies
                .Domain.GetTypes()
                .Where(t => t.GetCustomAttribute<StronglyTypedIdAttribute>() is not null)
        );

    [Fact]
    public void IsEnforced()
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
}
