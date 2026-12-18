namespace Sulimov.TelegramMcp.Tools.Tests;

using Microsoft.Extensions.DependencyInjection;
using Sulimov.TelegramMcp.TelegramClient;

[TestClass]
public sealed class ServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddTelegramMcpTools_WhenOptionsAreSet_RegistersTelegramClientOptions()
    {
        // Arrange
        ServiceCollection services = new();
        TelegramMcpToolsOptions options = new()
        {
            ApiId = "123",
            ApiHash = "0123456789abcdef0123456789abcdef",
            MaxParallelSearches = 2,
        };

        // Act
        services.AddTelegramMcpTools(options);

        // Assert
        var telegramOptions = (TelegramClientOptions)GetSingletonInstance(services, typeof(TelegramClientOptions));
        Assert.AreEqual("123", telegramOptions.ApiId);
        Assert.AreEqual("0123456789abcdef0123456789abcdef", telegramOptions.ApiHash);
        Assert.AreEqual(2, telegramOptions.MaxParallelSearches);
    }

    [TestMethod]
    public void AddTelegramMcpTools_WhenOptionsAreSet_RegistersToolsOptions()
    {
        // Arrange
        ServiceCollection services = new();
        TelegramMcpToolsOptions options = new()
        {
            DefaultPageSize = 50,
            MaxMatches = 500,
        };

        // Act
        services.AddTelegramMcpTools(options);

        // Assert
        var toolsOptions = (ToolsOptions)GetSingletonInstance(services, typeof(ToolsOptions));
        Assert.AreEqual(50, toolsOptions.DefaultPageSize);
        Assert.AreEqual(500, toolsOptions.MaxMatches);
    }

    [TestMethod]
    public void AddTelegramMcpTools_WhenOptionsAreDefault_RegistersDefaultLimits()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddTelegramMcpTools(new TelegramMcpToolsOptions());

        // Assert
        var telegramOptions = (TelegramClientOptions)GetSingletonInstance(services, typeof(TelegramClientOptions));
        var toolsOptions = (ToolsOptions)GetSingletonInstance(services, typeof(ToolsOptions));
        Assert.AreEqual(string.Empty, telegramOptions.ApiId);
        Assert.AreEqual(string.Empty, telegramOptions.ApiHash);
        Assert.AreEqual(4, telegramOptions.MaxParallelSearches);
        Assert.AreEqual(20, toolsOptions.DefaultPageSize);
        Assert.AreEqual(1000, toolsOptions.MaxMatches);
    }

    [TestMethod]
    public void AddTelegramMcpTools_WhenCalled_RegistersTelegramClientWrapperAsSingleton()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddTelegramMcpTools(new TelegramMcpToolsOptions());

        // Assert
        ServiceDescriptor descriptor = services.Single(service => service.ServiceType == typeof(ITelegramClientWrapper));
        Assert.AreEqual(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.AreEqual(typeof(TelegramClientWrapper), descriptor.ImplementationType);
    }

    [TestMethod]
    public void AddTelegramMcpTools_WhenCalled_RegistersMessageSearchServiceAsSingleton()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        IServiceCollection result = services.AddTelegramMcpTools(new TelegramMcpToolsOptions());

        // Assert
        ServiceDescriptor descriptor = services.Single(service => service.ServiceType == typeof(IMessageSearchService));
        Assert.AreSame(services, result);
        Assert.AreEqual(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.AreEqual(typeof(MessageSearchService), descriptor.ImplementationType);
    }

    [TestMethod]
    public void AddTelegramAuthorization_WhenCalled_RegistersAuthorizationWrapperAsSingleton()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        IServiceCollection result = services.AddTelegramAuthorization();

        // Assert
        ServiceDescriptor descriptor = services.Single(service => service.ServiceType == typeof(ITelegramAuthorizationClientWrapper));
        Assert.AreSame(services, result);
        Assert.AreEqual(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.AreEqual(typeof(TelegramAuthorizationClientWrapper), descriptor.ImplementationType);
    }

    [TestMethod]
    public void AddTelegramAuthorization_WhenCalled_RegistersAuthorizationServiceAsTransient()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddTelegramAuthorization();

        // Assert
        ServiceDescriptor descriptor = services.Single(service => service.ServiceType == typeof(IAuthorizationService));
        Assert.AreEqual(ServiceLifetime.Transient, descriptor.Lifetime);
        Assert.AreEqual(typeof(AuthorizationService), descriptor.ImplementationType);
    }

    private static object GetSingletonInstance(ServiceCollection services, Type serviceType)
    {
        ServiceDescriptor descriptor = services.Single(service => service.ServiceType == serviceType);
        Assert.AreEqual(ServiceLifetime.Singleton, descriptor.Lifetime);
        return descriptor.ImplementationInstance!;
    }
}
