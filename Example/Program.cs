using Shared.Host;

var host = new SharedHostBuilder().Build(args);

await host.RunAsync();
