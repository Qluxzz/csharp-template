using System.Reflection;
using Microsoft.AspNetCore.Routing;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Controllers are the only endpoint shape the shared host offers, so no minimal API
/// registration is reachable through it.
/// </summary>
public class SharedHostExposesNoMinimalApiRegistration
{
    internal static IEnumerable<MethodInfo> HostMethods() =>
        ArchitectureQuery.Required("shared host public methods", () =>
            typeof(SharedHost).GetMethods(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
            )
        );

    [Fact]
    public void IsEnforced()
    {
        // Build hands back a SharedHost, so keeping handler registration off its public surface
        // is what leaves controllers as the only way to add an endpoint. MapHub stays because
        // SignalR hubs are opt-in via WithSignalR and are not request handlers. See "Controllers
        // and typed results" in docs/CSHARP.md.
        var violations = HostMethods()
            .Where(m =>
                m.GetParameters().Any(p => typeof(Delegate).IsAssignableFrom(p.ParameterType))
            )
            .Select(m => m.Name)
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"SharedHost must not expose minimal API registration (declare controllers in the entry project — see docs/CSHARP.md): {string.Join(", ", violations)}"
        );

        // Exposing the WebApplication (an IEndpointRouteBuilder) would reopen the same door.
        Assert.False(typeof(IEndpointRouteBuilder).IsAssignableFrom(typeof(SharedHost)));
        Assert.DoesNotContain(
            typeof(SharedHost).GetProperties(BindingFlags.Public | BindingFlags.Instance),
            property => typeof(IEndpointRouteBuilder).IsAssignableFrom(property.PropertyType)
        );
    }
}
