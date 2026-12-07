namespace Shared.Host.Test.Architecture;

/// <summary>
/// Runs a reflection selector and throws when it matches nothing. Without this, a rule written
/// as Assert.Empty(violations) could pass without checking anything.
/// </summary>
internal static class ArchitectureQuery
{
    public static IEnumerable<T> Required<T>(string description, Func<IEnumerable<T>> selector)
    {
        var items = selector().ToList();

        if (items.Count == 0)
        {
            throw new InvalidOperationException(
                $"The {description} selector matched nothing, so its rule would check nothing. "
                    + "Check the selector and ArchitectureAssemblies."
            );
        }

        return items;
    }
}
