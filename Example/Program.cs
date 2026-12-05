using Shared.Host;

var host = new SharedHostBuilder().Build(args);

host.MapGet("/", () => "Hello, World!");

await host.RunAsync();
