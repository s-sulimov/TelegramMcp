namespace Sulimov.TelegramMcp.CLI;

using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Sulimov.TelegramMcp.TelegramClient;
using Sulimov.TelegramMcp.Tools;

/// <summary>Entry point for the Telegram MCP server and authorization command.</summary>
internal static partial class Program
{
    private const string WTelegramLogCategory = "WTelegram";

    private static async Task<int> Main(string[] args)
    {
        var authMode = args.Contains(AuthCommand.Flag, StringComparer.OrdinalIgnoreCase);

        // "--auth" is a value-less flag, which the command line configuration provider cannot parse.
        var configArgs = args.Where(a => !string.Equals(a, AuthCommand.Flag, StringComparison.OrdinalIgnoreCase)).ToArray();

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = configArgs,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddCommandLine(configArgs, AuthCommand.SwitchMappings);

        builder.Logging.ClearProviders();

        if (authMode)
        {
            ConfigureAuthorization(builder);
        }
        else
        {
            ConfigureServer(builder);
        }

        using IHost host = builder.Build();

        ConfigureWTelegramLogging(host.Services);

        if (authMode)
        {
            return await host.Services.GetRequiredService<AuthCommand>().ExecuteAsync();
        }

        await host.RunAsync();
        return 0;
    }

    private static void ConfigureAuthorization(HostApplicationBuilder builder)
    {
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddTransient<IAuthorizationService, AuthorizationService>();
        builder.Services.AddTransient<AuthCommand>();
        builder.Logging.AddFilter(WTelegramLogCategory, LogLevel.Warning);
    }

    private static void ConfigureServer(HostApplicationBuilder builder)
    {
        ConfigureFileLogging(builder);
        TelegramClientOptions telegramOptions = CreateTelegramOptions(builder.Configuration);
        telegramOptions.Warning = warning => Log.Logger.Warning("{Warning}", warning);

        builder.Services.AddSingleton(telegramOptions);
        builder.Services.AddSingleton(CreateToolsOptions(builder.Configuration, telegramOptions));
        builder.Services.AddSingleton<IFolderMessageSearchService, FolderMessageSearchService>();
        builder.Services.AddSingleton<TelegramTools>();
        builder.Services.AddMcpServer()
            .WithStdioServerTransport()
            .WithTools<TelegramTools>();
    }

    private static void ConfigureFileLogging(HostApplicationBuilder builder)
    {
        var logPath = builder.Configuration["Logging:File:Path"];
        if (string.IsNullOrWhiteSpace(logPath))
        {
            logPath = Path.Combine(AppContext.BaseDirectory, "logs", "telegramMcp-.log");
        }

        LogEventLevel minimumLevel = Enum.TryParse(builder.Configuration["Logging:File:Level"], true, out LogEventLevel parsed)
            ? parsed
            : LogEventLevel.Information;

        var retainedFiles = int.TryParse(builder.Configuration["Logging:File:RetainedFiles"], out var retained) && retained > 0
            ? retained
            : 31;

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .Enrich.With<EventNameEnricher>()
            .WriteTo.File(
                logPath,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {EventName:l} {Message:lj}{NewLine}{Exception}",
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: retainedFiles,
                shared: true)
            .CreateLogger();
        builder.Logging.AddSerilog(Log.Logger, dispose: true);
    }

    private static TelegramClientOptions CreateTelegramOptions(ConfigurationManager configuration)
    {
        return new TelegramClientOptions
        {
            ApiId = int.TryParse(configuration[AuthCommand.ApiIdKey], out var apiId) ? apiId : 0,
            ApiHash = configuration[AuthCommand.ApiHashKey] ?? string.Empty,
            Phone = configuration[AuthCommand.PhoneKey] ?? string.Empty,
            SessionPathName = Path.Combine(AppContext.BaseDirectory, AuthorizationService.SessionFileName),
            MaxMatches = int.TryParse(configuration["Telegram:MaxMatches"], out var maxMatches) && maxMatches > 0
                ? maxMatches
                : 1000,
            MaxParallelSearches = int.TryParse(configuration["Telegram:MaxParallelSearches"], out var parallel) && parallel > 0
                ? parallel
                : 4,
        };
    }

    private static ToolsOptions CreateToolsOptions(ConfigurationManager configuration, TelegramClientOptions telegramOptions)
    {
        var configuredPageSize = int.TryParse(configuration["Tools:DefaultPageSize"], out var pageSize) ? pageSize : 20;
        return new ToolsOptions
        {
            DefaultPageSize = configuredPageSize is >= 1 and <= 100 ? configuredPageSize : 20,
            MaxMatches = telegramOptions.MaxMatches,
        };
    }

    private static void ConfigureWTelegramLogging(IServiceProvider services)
    {
        Microsoft.Extensions.Logging.ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(WTelegramLogCategory);
        WTelegram.Helpers.Log = (level, message) =>
        {
            var logLevel = (LogLevel)level;
            switch (logLevel)
            {
                case LogLevel.Trace:
                    LogWTelegramTrace(logger, message);
                    break;
                case LogLevel.Debug:
                    LogWTelegramDebug(logger, message);
                    break;
                case LogLevel.Information:
                    LogWTelegramInformation(logger, message);
                    break;
                case LogLevel.Warning:
                    LogWTelegramWarning(logger, message);
                    break;
                case LogLevel.Error:
                    LogWTelegramError(logger, message);
                    break;
                case LogLevel.Critical:
                    LogWTelegramCritical(logger, message);
                    break;
            }
        };
    }

    [LoggerMessage(EventName = "WTelegramTrace", Level = LogLevel.Trace, Message = "{message}")]
    private static partial void LogWTelegramTrace(Microsoft.Extensions.Logging.ILogger logger, string message);

    [LoggerMessage(EventName = "WTelegramDebug", Level = LogLevel.Debug, Message = "{message}")]
    private static partial void LogWTelegramDebug(Microsoft.Extensions.Logging.ILogger logger, string message);

    [LoggerMessage(EventName = "WTelegramInformation", Level = LogLevel.Information, Message = "{message}")]
    private static partial void LogWTelegramInformation(Microsoft.Extensions.Logging.ILogger logger, string message);

    [LoggerMessage(EventName = "WTelegramWarning", Level = LogLevel.Warning, Message = "{message}")]
    private static partial void LogWTelegramWarning(Microsoft.Extensions.Logging.ILogger logger, string message);

    [LoggerMessage(EventName = "WTelegramError", Level = LogLevel.Error, Message = "{message}")]
    private static partial void LogWTelegramError(Microsoft.Extensions.Logging.ILogger logger, string message);

    [LoggerMessage(EventName = "WTelegramCritical", Level = LogLevel.Critical, Message = "{message}")]
    private static partial void LogWTelegramCritical(Microsoft.Extensions.Logging.ILogger logger, string message);

    private sealed class EventNameEnricher : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
        {
            if (logEvent.Properties.TryGetValue("EventId", out LogEventPropertyValue? eventId) &&
                eventId is StructureValue structure &&
                structure.Properties.FirstOrDefault(property => property.Name == "Name")?.Value is ScalarValue { Value: string name })
            {
                logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("EventName", name));
            }
        }
    }
}
