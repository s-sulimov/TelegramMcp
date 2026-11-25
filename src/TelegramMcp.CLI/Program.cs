namespace Sulimov.TelegramMcp.CLI;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sulimov.TelegramMcp.TelegramClient;

internal static class Program
{
    private const string WTelegramLogCategory = "WTelegram";

    private static async Task<int> Main(string[] args)
    {
        var authMode = args.Contains(AuthCommand.Flag, StringComparer.OrdinalIgnoreCase);

        // "--auth" is a value-less flag, which the command line configuration provider cannot parse.
        var configArgs = args.Where(a => !string.Equals(a, AuthCommand.Flag, StringComparison.OrdinalIgnoreCase)).ToArray();

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = configArgs });
        builder.Configuration.AddCommandLine(configArgs, AuthCommand.SwitchMappings);

        // stdout is reserved for the MCP stdio transport, so all logs go to stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        if (authMode)
        {
            builder.Services.AddTransient<IAuthorizationService, AuthorizationService>();
            builder.Services.AddTransient<AuthCommand>();

            // Keep only warnings and errors from the library's noisy connection/trace output.
            builder.Logging.AddFilter(WTelegramLogCategory, LogLevel.Warning);
        }

        using var host = builder.Build();

        if (authMode)
        {
            // WTelegram.Helpers.Log is static and writes to the console by default; forward it to ILogger instead.
            var wTelegramLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(WTelegramLogCategory);
            WTelegram.Helpers.Log = (level, message) => wTelegramLogger.Log((LogLevel)level, "{Message}", message);

            return await host.Services.GetRequiredService<AuthCommand>().ExecuteAsync();
        }

        Console.Error.WriteLine("MCP server mode is not implemented yet.");
        Console.Error.WriteLine();
        Console.Error.WriteLine(AuthCommand.Usage);
        return 1;
    }
}
