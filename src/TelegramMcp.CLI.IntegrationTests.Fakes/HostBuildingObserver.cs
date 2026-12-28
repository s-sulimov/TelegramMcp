namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NSubstitute;

/// <summary>
/// Replaces a CLI service with the mock set up by the test when the hosting diagnostic listener reports that the CLI is building its host.
/// </summary>
public sealed class HostBuildingObserver : IObserver<KeyValuePair<string, object?>>
{
    private const string HostBuildingEventName = "HostBuilding";

    /// <inheritdoc />
    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key != HostBuildingEventName || value.Value is not IHostBuilder hostBuilder)
        {
            return;
        }

        hostBuilder.ConfigureServices((_, services) => ReplaceServiceWithMock(services));
    }

    /// <inheritdoc />
    public void OnCompleted()
    {
    }

    /// <inheritdoc />
    public void OnError(Exception error)
    {
    }

    private static void ReplaceServiceWithMock(IServiceCollection services)
    {
        (MethodInfo setupMethod, var setupValues) = MockSetupHelper.ResolveMethodCall(
            FakeEnvironment.GetRequiredValue(FakeEnvironment.MockSetupVariable));
        var callLogPath = FakeEnvironment.GetRequiredValue(FakeEnvironment.CallLogPathVariable);

        Type serviceType = setupMethod.GetParameters()[0].ParameterType;
        var mock = Substitute.For([serviceType], []);
        setupMethod.Invoke(null, [mock, .. setupValues]);
        mock.ClearReceivedCalls();

        // The container disposes only what it creates itself, so the mock is registered through a factory, like the real service.
        services.Replace(ServiceDescriptor.Singleton(serviceType, _ => mock));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => MockCallLog.Write(mock, callLogPath);
    }
}
