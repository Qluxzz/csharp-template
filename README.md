# C# template

This template contains everything I normally use when building a C# application and comments about each component.

Language-level C# conventions and footguns live in [docs/CSHARP.md](./docs/CSHARP.md); this README covers what the template ships and how its pieces fit together.

# Example

[`Example`](Example/Example.csproj) is a minimal web app that references `Shared.Host`, so `dotnet run --project Example` gives you a running host to start from. It's the entry project, so [`appsettings.json`](Example/appsettings.json) lives there: configuration is read from the content root of the app that calls `SharedHostBuilder.Build`, never from a library.

Endpoints are controllers: [`Example/Controllers/HelloController.cs`](Example/Controllers/HelloController.cs) is the reference shape, and `SharedHostBuilder.Build` already calls `AddControllers()` and `MapControllers()`, so a controller in the entry project is routed without extra registration.

# Directory.Build.props

This is the shared settings for all new projects, this ensures you don't have to setup anything when creating a new project in the solution, every warning and error and styling and linting should be inherited from this file to your project.

# Directory.Packages.props

This project uses centralized package management so all packages used and their versions are defined in this one file. Since we treat warnings as errors if multiple packages had different versions and you have a project dependency you will get an error when it's trying to resolve the package version since they differ. This solves it and simplifies the package version handling by just using a single version for that package in all of your projects.

Central transitive pinning also applies these versions to transitive dependencies. Add a `PackageVersion` here to update a transitive package without adding a direct reference to each project. NuGet rejects a centrally pinned version lower than a dependency requires; update the central version to resolve the conflict. Regenerate the lock files with `dotnet restore --force-evaluate` after changing package versions or pinning settings.

# Formatting

[CSharpier](https://csharpier.com/) is an opinionated code formatter, think Prettier for JavaScript/TypeScript but for C#. The reasoning behind using CSharpier is the same with using Prettier, I don't care about the formatting as long as everyone formats their code the same way and I want it to be automatically formatted. This helps out tremendously in code reviews where you can see clearly what has changed instead of someone adding a line break somewhere.

# Pipeline

The included pipeline verifies all files are formatted using csharpier, builds the solution, and runs all tests.

# Analyzers

## Microsoft.VisualStudio.Threading.Analyzers:

This analyzer makes sure you're handling Tasks in C# correctly, i.e awaiting them correctly, since synchronously waiting on Task, ValueTask, or awaiters is dangerous and may cause dead locks.

## Nullable.Extended.Analyzer

This analyzer forbids the null forgiving operator, using it indicates a modelling issue, if you want to say that you know this not to be null at this point, why don't you model your types correctly so they cannot be null at this point? Usually however using the following `?? throw new Exception("include as much info you need to debug the issue if it unexpectedly was null here")` is a much better solution to using the null forgiving operator which will just result in a NullReferenceException without any info to how the object looked at the time of the exception

# Entity Framework

Database mapping, repository, and query patterns live in [docs/PERSISTENCE.md](./docs/PERSISTENCE.md#mapping-entities-and-queries-with-ef-core); what follows is how this template wires them up.

## Storing type-safe IDs

[Type-safe IDs](docs/CSHARP.md#type-safe-ids) travel over the wire as prefixed strings, but in the database you want the `Guid` they wrap stored in a real `uuid` column — not an `example_...` string. EF Core doesn't know how to map a `UserId` struct on its own, and registering a `ValueConverter` for every id by hand gets old fast.

Because every id is marked with `[StronglyTypedId]`, and the template gives each one a private `Value` property and a private `Guid` constructor, you can register one `ValueConverterSelector` that converts _every_ id to its backing `Guid`. It selects on the attribute rather than the namespace, since other parsed types such as `Auth0Id` live in `Shared.Domain` too. Add a new id and it's covered automatically, no per-id registration:

```csharp
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StronglyTypedIds;

namespace Shared.Database;

public class StronglyTypedIdValueConverterSelector(ValueConverterSelectorDependencies dependencies)
    : ValueConverterSelector(dependencies)
{
    // The dictionary in the base type is private, so we need our own one here.
    private readonly ConcurrentDictionary<
        (Type ModelClrType, Type ProviderClrType),
        ValueConverterInfo
    > _converters = new();

    public override IEnumerable<ValueConverterInfo> Select(
        Type modelClrType,
        Type? providerClrType = null
    )
    {
        var baseConverters = base.Select(modelClrType, providerClrType);
        foreach (var converter in baseConverters)
        {
            yield return converter;
        }

        // Extract the "real" type T from Nullable<T> if required
        var underlyingModelType = UnwrapNullableType(modelClrType);
        var underlyingProviderType = UnwrapNullableType(providerClrType);

        // 'null' means 'get any value converters for the modelClrType'
        if (underlyingProviderType is null || underlyingProviderType == typeof(Guid))
        {
            if (underlyingModelType?.GetCustomAttribute<StronglyTypedIdAttribute>() is not null)
            {
                yield return _converters.GetOrAdd(
                    (underlyingModelType, typeof(Guid)),
                    _ =>
                    {
                        // Create conversion expressions
                        var valueProperty = underlyingModelType.GetProperty(
                            "Value",
                            System.Reflection.BindingFlags.NonPublic
                                | System.Reflection.BindingFlags.Instance
                        );
                        if (valueProperty is null)
                            throw new InvalidOperationException(
                                $"Type {underlyingModelType.Name} must have a 'Value' property"
                            );

                        // Create: id => id.Value
                        var modelParam = Expression.Parameter(underlyingModelType, "id");
                        var convertToProvider = Expression.Lambda(
                            Expression.Property(modelParam, valueProperty),
                            modelParam
                        );

                        // Create: guid => new TId(guid)
                        var guidParam = Expression.Parameter(typeof(Guid), "guid");
                        var constructor = underlyingModelType.GetConstructor(
                            System.Reflection.BindingFlags.NonPublic
                                | System.Reflection.BindingFlags.Instance,
                            [typeof(Guid)]
                        );
                        if (constructor is null)
                            throw new InvalidOperationException(
                                $"Type {underlyingModelType.Name} must have a constructor accepting Guid"
                            );

                        var convertFromProvider = Expression.Lambda(
                            Expression.New(constructor, guidParam),
                            guidParam
                        );

                        // Create the converter type
                        var converterType = typeof(ValueConverter<,>).MakeGenericType(
                            underlyingModelType,
                            typeof(Guid)
                        );

                        ValueConverter factory(ValueConverterInfo info) =>
                            (ValueConverter)(
                                Activator.CreateInstance(
                                    converterType,
                                    convertToProvider,
                                    convertFromProvider,
                                    info.MappingHints
                                )
                                ?? throw new Exception(
                                    $"Failed to create instance for type {converterType}"
                                )
                            );

                        return new ValueConverterInfo(underlyingModelType, typeof(Guid), factory);
                    }
                );
            }
        }
    }

    private static Type? UnwrapNullableType(Type? type)
    {
        if (type is null)
        {
            return null;
        }

        return Nullable.GetUnderlyingType(type) ?? type;
    }
}
```

Then register it once when configuring the `DbContext`, so it applies to the whole model:

```csharp
options
    .ReplaceService<IValueConverterSelector, StronglyTypedIdValueConverterSelector>()
    .UseNpgsql(/* ... */);
```

It reaches each id's backing `Guid` by reflecting over the private `Value` property and constructor the template generates, which is what lets one selector cover every id instead of a hand-written `ValueConverter` per type.

