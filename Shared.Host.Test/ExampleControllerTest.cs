using Example.Controllers;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Shared.Host.Test;

public class ExampleControllerTest
{
    private static readonly string[] _noArgs = [];

    [Fact]
    public async Task HelloControllerIsMappedByTheHost()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new SharedHostBuilder().Build(_noArgs, (_, services) =>
        {
            // This is what .UseTestServer does
            services.AddSingleton<IHostLifetime, NoopHostLifetime>();
            services.AddSingleton<IServer, TestServer>();

            // The host discovers controllers from the entry assembly, which is the test
            // assembly here. Register Example's controllers the way its own startup, where the
            // entry assembly is Example, would.
            services.AddControllers().AddApplicationPart(typeof(HelloController).Assembly);
        });

        await host.StartAsync(cancellationToken);

        var response = await host.GetTestClient().GetStringAsync("/", cancellationToken);

        Assert.Equal(@"""Hello, World!""", response);
    }
}
