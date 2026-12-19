namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

using System.Diagnostics;

/// <summary>
/// Finds the "Microsoft.Extensions.Hosting" diagnostic listener among the listeners created in the process and subscribes <see cref="HostBuildingObserver"/> to its events.
/// </summary>
public sealed class HostingListenerObserver : IObserver<DiagnosticListener>
{
    private const string HostingListenerName = "Microsoft.Extensions.Hosting";

    /// <inheritdoc />
    public void OnNext(DiagnosticListener value)
    {
        if (value.Name != HostingListenerName)
        {
            return;
        }

        value.Subscribe(new HostBuildingObserver());
    }

    /// <inheritdoc />
    public void OnCompleted()
    {
    }

    /// <inheritdoc />
    public void OnError(Exception error)
    {
    }
}
