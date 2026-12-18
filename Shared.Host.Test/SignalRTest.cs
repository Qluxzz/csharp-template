using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Shared.Host.Test;

public class SignalRTest
{
    private static readonly string[] _osAssignedPort = ["--urls=http://127.0.0.1:0"];

    [Fact]
    public async Task SignalRHubShouldWorkAsExpected()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new SharedHostBuilder().WithSignalR().Build(_osAssignedPort);

        host.MapHub<TestHub>(ITestHub.Pattern);

        await host.StartAsync(cancellationToken);

        var url = HubUrl(host);

        var connection = new HubConnectionBuilder().WithUrl(url).WithAutomaticReconnect().Build();

        await connection.StartAsync(cancellationToken);

        Assert.Equal(HubConnectionState.Connected, connection.State);

        await connection.StopAsync(cancellationToken);

        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task SignalRHubWithBearerTokenShouldConnectWhenSupplied()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (key, token) = Test();

        var host = new SharedHostBuilder()
            .WithSignalR()
            .WithBearerToken(new(JwtAudience.Parse("test-api"), JwtIssuer.Parse("test"), key))
            .Build(_osAssignedPort);

        host.MapHub<TestHub>(ITestHub.Pattern);

        await host.StartAsync(cancellationToken);

        var url = HubUrl(host);

        var connection = new HubConnectionBuilder()
            .WithUrl(url, options =>
            {
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .WithAutomaticReconnect()
            .Build();

        await connection.StartAsync(cancellationToken);

        Assert.Equal(HubConnectionState.Connected, connection.State);

        await connection.StopAsync(cancellationToken);

        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task SignalRHubWithBearerTokenShouldReturnUnauthorizedWhenNotSupplied()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (key, token) = Test();

        var host = new SharedHostBuilder()
            .WithSignalR()
            .WithBearerToken(new(JwtAudience.Parse("test-api"), JwtIssuer.Parse("test"), key))
            .Build(_osAssignedPort);

        host.MapHub<TestHub>(ITestHub.Pattern);

        await host.StartAsync(cancellationToken);

        var url = HubUrl(host);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            // Did not provide a required bearer token
            var connection = new HubConnectionBuilder()
                .WithUrl(url)
                .WithAutomaticReconnect()
                .Build();

            await connection.StartAsync(cancellationToken);
        });
        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);

        await host.StopAsync(cancellationToken);
    }

    private interface ITestHub
    {
        public const string Pattern = "/test-hub";
    }

    private class TestHub : Hub<ITestHub> { }

    private static string HubUrl(SharedHost host)
    {
        var address = host
            .Services.GetRequiredService<IServer>()
            .Features.GetRequiredFeature<IServerAddressesFeature>()
            .Addresses.Single();
        return $"{address}{ITestHub.Pattern}";
    }

    private static (SymmetricSecurityKey SigningKey, string Token) Test()
    {
        var secret = "G2/Mtrmo1zRVI1zbDJplNh2p3X9hysFUiFRVZzW+D3s=";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, "genericUser"),
            new Claim("role", "admin"),
        };

#pragma warning disable RS0030 // Do not use banned APIs, required by contract
        var token = new JwtSecurityToken(
            issuer: "test",
            audience: "test-api",
            claims: claims,
            expires: DateTime.UtcNow.AddDays(30),
            signingCredentials: creds
        );
#pragma warning restore RS0030 // Do not use banned APIs

        return (key, new JwtSecurityTokenHandler().WriteToken(token));
    }
}
