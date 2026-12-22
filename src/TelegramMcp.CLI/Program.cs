namespace Sulimov.TelegramMcp.CLI;

using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Sulimov.TelegramMcp.TelegramClient;
using Sulimov.TelegramMcp.Tools;

/// <summary>Entry point for the Telegram MCP server and authorization command.</summary>
internal static partial class Program
{
    private const string WTelegramLogCategory = "WTelegram";
    private const string McpLogCategory = "ModelContextProtocol";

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

        StopOnClientDisconnect(host.Services);
        await host.RunAsync();
        return 0;
    }

    private static void ConfigureAuthorization(HostApplicationBuilder builder)
    {
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddTelegramAuthorization();
        builder.Services.AddTransient<AuthCommand>();
        builder.Logging.AddFilter(WTelegramLogCategory, LogLevel.Warning);
    }

    private static void ConfigureServer(HostApplicationBuilder builder)
    {
        ConfigureFileLogging(builder);
        builder.Services.AddTelegramMcpTools(CreateTelegramMcpToolsOptions(builder.Configuration));
        builder.Services.AddSingleton<SearchHistoryService>();
        builder.Services.AddSingleton<IChatStatisticsService, ChatStatisticsService>();
        builder.Services.AddMcpServer()
            .WithStdioServerTransport()
            .WithTools<TelegramTools>()
            .WithTools<HistoryTools>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolArgumentTypeFilter.Apply))
            .WithRequestFilters(filters => filters.AddCallToolFilter(ValidateExportArguments));
    }

    private static McpRequestHandler<CallToolRequestParams, CallToolResult> ValidateExportArguments(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return (request, cancellationToken) =>
        {
            var isExport = request.Params?.Name == HistoryTools.ExportToolName;
            if (isExport)
            {
                if (request.Params?.Arguments?.ContainsKey("fileName") != true)
                {
                    throw new ArgumentException("fileName is required.");
                }
            }

            return next(request, cancellationToken);
        };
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
            .Filter.ByExcluding(IsCanceledMcpRequest)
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

    /// <summary>
    /// Detects the record in which the MCP library reports a canceled request as a failed one with a stack trace.
    /// The tool writes its own record about the cancellation.
    /// </summary>
    private static bool IsCanceledMcpRequest(LogEvent logEvent) =>
        logEvent.Exception is OperationCanceledException &&
        logEvent.Properties.TryGetValue(Constants.SourceContextPropertyName, out LogEventPropertyValue? sourceContext) &&
        sourceContext is ScalarValue { Value: string category } &&
        category.StartsWith(McpLogCategory, StringComparison.Ordinal);

    private static TelegramMcpToolsOptions CreateTelegramMcpToolsOptions(ConfigurationManager configuration)
    {
        return new TelegramMcpToolsOptions
        {
            ApiId = configuration[AuthCommand.ApiIdKey]?.Trim() ?? string.Empty,
            ApiHash = configuration[AuthCommand.ApiHashKey] ?? string.Empty,
            MaxParallelSearches = int.TryParse(configuration["Telegram:MaxParallelSearches"], out var parallel) && parallel > 0
                ? parallel
                : ToolsConstants.DefaultMaxParallelSearches,
            DefaultPageSize = int.TryParse(configuration["Tools:DefaultPageSize"], out var pageSize) && pageSize is >= 1 and <= 100
                ? pageSize
                : ToolsConstants.DefaultPageSize,
            MaxMatches = int.TryParse(configuration["Tools:MaxMatches"], out var maxMatches) && maxMatches > 0
                ? maxMatches
                : ToolsConstants.DefaultMaxMatches,
        };
    }

    /// <summary>
    /// Stops the server as soon as the client closes stdin. The MCP library itself stops it only after the running tool calls complete.
    /// </summary>
    private static void StopOnClientDisconnect(IServiceProvider services)
    {
        ITransport transport = services.GetRequiredService<ITransport>();
        IHostApplicationLifetime lifetime = services.GetRequiredService<IHostApplicationLifetime>();
        _ = transport.MessageReader.Completion.ContinueWith(_ => lifetime.StopApplication(), TaskScheduler.Default);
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
