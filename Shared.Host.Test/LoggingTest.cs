using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Shared.Host.Test;

public class LoggingTest
{
    /// <summary>
    /// The app owns appsettings.json, so the host must leave the console format to the Logging
    /// section. A configure delegate in code runs after configuration binding and would win over
    /// it without warning.
    /// </summary>
    [Fact]
    public void ConsoleOutputShouldUseTheConfiguredFormatterOptions()
    {
        var host = new SharedHostBuilder().Build([
            "--Logging:Console:FormatterName=simple",
            "--Logging:Console:FormatterOptions:TimestampFormat=HH:mm:ss.fff zzz ",
            "--Logging:Console:FormatterOptions:SingleLine=true",
            "--Logging:Console:FormatterOptions:UseUtcTimestamp=true",
        ]);

        var console = host
            .Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>()
            .CurrentValue;
        var formatter = host
            .Services.GetRequiredService<IOptionsMonitor<SimpleConsoleFormatterOptions>>()
            .CurrentValue;

        Assert.Equal(ConsoleFormatterNames.Simple, console.FormatterName);
        Assert.Equal("HH:mm:ss.fff zzz ", formatter.TimestampFormat);
        Assert.True(formatter.SingleLine);
        Assert.True(formatter.UseUtcTimestamp);
    }

    /// <summary>
    /// The host adds the middleware but leaves which parts of a request and response are logged
    /// to the app's HttpLogging section, so a consumer can add headers or bodies without a code
    /// change.
    /// </summary>
    [Fact]
    public void HttpLoggingFieldsShouldComeFromConfiguration()
    {
        var host = new SharedHostBuilder().Build([
            "--HttpLogging:LoggingFields=RequestProperties,ResponseBody",
        ]);

        var httpLogging = host
            .Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<HttpLoggingOptions>>()
            .Value;

        Assert.Equal(
            HttpLoggingFields.RequestProperties | HttpLoggingFields.ResponseBody,
            httpLogging.LoggingFields
        );
    }
}
