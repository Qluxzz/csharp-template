using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Shared.Host.Test.Architecture;

/// <summary>
/// Controller actions declare their responses as typed results, so the OpenAPI contract cannot
/// drift from the code.
/// </summary>
public class ControllerActionsShouldOnlyReturnTypedResults
{
    internal static IEnumerable<Type> AppControllers() =>
        ArchitectureQuery.Required("app controllers", () =>
            ArchitectureAssemblies
                .App.GetExportedTypes()
                .Where(t => t.IsSubclassOf(typeof(ControllerBase)) && !t.IsAbstract)
        );

    internal static IEnumerable<MethodInfo> ControllerActions() =>
        ArchitectureQuery.Required("app controller actions", () =>
            AppControllers()
                .SelectMany(t =>
                    t.GetMethods(
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                    )
                )
                .Where(m =>
                    m.GetCustomAttribute<NonActionAttribute>() is null
                    && (
                        m.GetCustomAttribute<HttpMethodAttribute>() is not null
                        || m.GetCustomAttribute<RouteAttribute>() is not null
                    )
                )
        );

    [Fact]
    public void IsEnforced()
    {
        // A typed result makes the compiler reject a response the signature doesn't declare, so
        // the OpenAPI contract cannot drift from the code. IActionResult, IResult, object and
        // string declare nothing, so their responses are only as honest as the attributes
        // someone remembered to update. See "Controllers and typed results" in docs/CSHARP.md.
        var violations = ControllerActions()
            .Where(action => !ReturnsTypedResults(action.ReturnType))
            .Select(action =>
                $"{action.DeclaringType?.FullName}.{action.Name} returns {action.ReturnType}"
            )
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"Controller actions must return a typed result (Microsoft.AspNetCore.Http.HttpResults, optionally wrapped in Task/ValueTask; Results<...> for several outcomes) — see docs/CSHARP.md: {string.Join(", ", violations)}"
        );
    }

    private static Type UnwrapTask(Type returnType)
    {
        if (
            returnType.IsGenericType
            && (
                returnType.GetGenericTypeDefinition() == typeof(Task<>)
                || returnType.GetGenericTypeDefinition() == typeof(ValueTask<>)
            )
        )
        {
            return returnType.GetGenericArguments()[0];
        }

        return returnType;
    }

    private static bool ReturnsTypedResults(Type returnType)
    {
        var resultType = UnwrapTask(returnType);

        // HttpResults holds the IResult implementations and the Results<...> unions, and both
        // carry the response metadata OpenAPI publishes. IActionResult, IResult, object and
        // string declare nothing. Results<...> starts at two type arguments, so an action with a
        // single outcome returns the typed result directly (e.g. Ok<T>).
        return resultType.Namespace == "Microsoft.AspNetCore.Http.HttpResults";
    }
}
