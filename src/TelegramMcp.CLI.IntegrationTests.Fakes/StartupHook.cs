using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

/// <summary>
/// Startup hook that the .NET runtime runs before the CLI's Main when this assembly is listed in
/// the DOTNET_STARTUP_HOOKS environment variable. The runtime requires this exact type name in the global namespace.
/// </summary>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = "The .NET runtime looks up the startup hook type in the global namespace.")]
public static class StartupHook
{
    /// <summary>Subscribes to the hosting diagnostics to replace a CLI service with the mock set up by the test.</summary>
    public static void Initialize()
    {
        AssemblyLoadContext.Default.Resolving += LoadFromTestDirectory;
        DiagnosticListener.AllListeners.Subscribe(new HostingListenerObserver());
    }

    // The CLI directory has neither the test assembly nor NSubstitute: load them from the directory of this assembly.
    private static Assembly? LoadFromTestDirectory(AssemblyLoadContext loadContext, AssemblyName assemblyName)
    {
        var testDirectory = Path.GetDirectoryName(typeof(StartupHook).Assembly.Location)!;
        var assemblyPath = Path.Combine(testDirectory, $"{assemblyName.Name}.dll");
        return File.Exists(assemblyPath) ? loadContext.LoadFromAssemblyPath(assemblyPath) : null;
    }
}
