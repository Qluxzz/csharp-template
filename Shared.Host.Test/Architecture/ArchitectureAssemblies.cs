using System.Reflection;
using Example.Controllers;
using Shared.Domain;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// The assemblies the architecture tests inspect. Each rule keeps its own selector next to the
/// test, built from these handles.
/// </summary>
internal static class ArchitectureAssemblies
{
    public static Assembly Domain { get; } = typeof(ExampleId).Assembly;

    public static Assembly Host { get; } = typeof(SharedHost).Assembly;

    // Controllers belong to the entry project, not Shared.Host, so this looks at Example. The
    // test project references it for exactly this query.
    public static Assembly App { get; } = typeof(HelloController).Assembly;
}
