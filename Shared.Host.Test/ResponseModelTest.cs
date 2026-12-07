using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace Shared.Host.Test;

public class ResponseModelTest
{
    private static readonly string[] _noArgs = [];

    [Fact]
    public async Task NullableEnumsShouldBeDocumentedInSwaggerAsOptional()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new SharedHostBuilder()
            .WithSwagger()
            .Build(_noArgs, (_, services) =>
            {
                // This is what .UseTestServer does
                services.AddSingleton<IHostLifetime, NoopHostLifetime>();
                services.AddSingleton<IServer, TestServer>();
            });

        await host.StartAsync(cancellationToken);

        var response = await host.GetTestClient()
            .GetByteArrayAsync("/swagger/v1/swagger.json", cancellationToken);

        using var stream = new MemoryStream(response);

        var reader = new OpenApiJsonReader();

        var (document, diagnostic) = await reader.ReadAsync(
            stream,
            new Uri("http://localhost"),
            new(),
            cancellationToken
        );

        Assert.NotNull(diagnostic);
        Assert.Empty(diagnostic.Warnings);

        Assert.NotNull(document?.Components?.Schemas);
        var enumSchema = Assert.Contains(nameof(TestEnum), document.Components.Schemas);
        Assert.NotNull(enumSchema);

        var recordSchema = Assert.Contains(
            nameof(TestWithNullableEnum),
            document.Components.Schemas
        );
        Assert.NotNull(recordSchema.Properties);

        var recordSchemaEnumSchema = Assert.IsType<OpenApiSchemaReference>(
            recordSchema.Properties["nullable"]
        );

        Assert.Equal(recordSchemaEnumSchema.Target, enumSchema);
    }

    public record TestWithNullableEnum(TestEnum? Nullable);

    [Fact]
    public async Task EnumsShouldBeReturnedAsStrings()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new SharedHostBuilder()
            .WithSwagger()
            .Build(_noArgs, (_, services) =>
            {
                // This is what .UseTestServer does
                services.AddSingleton<IHostLifetime, NoopHostLifetime>();
                services.AddSingleton<IServer, TestServer>();
            });

        await host.StartAsync(cancellationToken);

        var response = await host.GetTestClient()
            .GetStringAsync("/response/enum-bar", cancellationToken);

        Assert.Contains(@"{""testEnum"":""bar""}", response);
    }

    [Fact]
    public async Task EnumsShouldBeDocumentedInSwaggerAsStrings()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new SharedHostBuilder()
            .WithSwagger()
            .Build(_noArgs, (_, services) =>
            {
                // This is what .UseTestServer does
                services.AddSingleton<IHostLifetime, NoopHostLifetime>();
                services.AddSingleton<IServer, TestServer>();
            });

        await host.StartAsync(cancellationToken);

        var response = await host.GetTestClient()
            .GetByteArrayAsync("/swagger/v1/swagger.json", cancellationToken);

        using var stream = new MemoryStream(response);

        var reader = new OpenApiJsonReader();

        var (document, diagnostic) = await reader.ReadAsync(
            stream,
            new Uri("http://localhost"),
            new(),
            cancellationToken
        );

        Assert.NotNull(diagnostic);
        Assert.Empty(diagnostic.Warnings);

        Assert.NotNull(document);
        Assert.NotNull(document.Components);
        Assert.NotNull(document.Components.Schemas);
        Assert.NotEmpty(document.Components.Schemas);
        Assert.NotEmpty(document.Paths);
        var schema = Assert.Contains(nameof(TestEnum), document.Components.Schemas);
        Assert.NotNull(schema.Enum);
        Assert.Equivalent(
            new List<string>() { "foo", "bar", "baz" },
            schema.Enum.Select(x => x.GetValue<string>())
        );
        Assert.Equal(Microsoft.OpenApi.JsonSchemaType.String, schema.Type);
    }

    public enum TestEnum
    {
        Foo,
        Bar,
        Baz,
    }

    public record TestWithEnum(TestEnum TestEnum);
}

[ApiController]
public class ResponseModelTestController : ControllerBase
{
    [HttpGet("/response/nullable-enum")]
    public Ok<ResponseModelTest.TestWithNullableEnum> NullableEnum() =>
        TypedResults.Ok(new ResponseModelTest.TestWithNullableEnum(ResponseModelTest.TestEnum.Baz));

    [HttpGet("/response/enum-bar")]
    public Ok<ResponseModelTest.TestWithEnum> EnumBar() =>
        TypedResults.Ok(new ResponseModelTest.TestWithEnum(ResponseModelTest.TestEnum.Bar));

    [HttpGet("/response/enum-baz")]
    public Ok<ResponseModelTest.TestWithEnum> EnumBaz() =>
        TypedResults.Ok(new ResponseModelTest.TestWithEnum(ResponseModelTest.TestEnum.Baz));
}
