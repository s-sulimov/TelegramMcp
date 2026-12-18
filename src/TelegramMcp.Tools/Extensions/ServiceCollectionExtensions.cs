namespace Microsoft.Extensions.DependencyInjection;

using Sulimov.TelegramMcp.TelegramClient;
using Sulimov.TelegramMcp.Tools;

/// <summary>Registers dependencies for Telegram MCP tools.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers dependencies for Telegram MCP tools.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="options">Telegram MCP tool configuration values.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddTelegramMcpTools(
        this IServiceCollection services,
        TelegramMcpToolsOptions options)
    {
        TelegramClientOptions telegramOptions = new()
        {
            ApiId = options.ApiId,
            ApiHash = options.ApiHash,
            MaxParallelSearches = options.MaxParallelSearches,
        };
        ToolsOptions toolsOptions = new()
        {
            DefaultPageSize = options.DefaultPageSize,
            MaxMatches = options.MaxMatches,
        };

        services.AddSingleton(telegramOptions);
        services.AddSingleton(toolsOptions);
        services.AddSingleton<ITelegramClientWrapper, TelegramClientWrapper>();
        services.AddSingleton<IMessageSearchService, MessageSearchService>();
        return services;
    }

    /// <summary>Registers dependencies for the Telegram account authorization.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddTelegramAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<ITelegramAuthorizationClientWrapper, TelegramAuthorizationClientWrapper>();
        services.AddTransient<IAuthorizationService, AuthorizationService>();
        return services;
    }
}
