[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>
/// Actions that MSTest runs once for the whole test assembly, not for a single test.
/// The class has no tests: MSTest requires <see cref="TestClassAttribute"/> to find the assembly-level methods.
/// </summary>
[TestClass]
public static class AssemblySetup
{
    private const int BlockedThreadsPerTest = 4;

    /// <summary>
    /// Lets the thread pool create enough threads at once. Reading the output of a CLI process blocks pool threads,
    /// and by default the pool adds the missing ones too slowly for the tests that run in parallel.
    /// </summary>
    /// <param name="context">The test context, required by MSTest.</param>
    [AssemblyInitialize]
    public static void ReserveThreadPoolThreads(TestContext context)
    {
        ThreadPool.GetMinThreads(out _, out var completionPortThreads);
        ThreadPool.SetMinThreads(Environment.ProcessorCount * BlockedThreadsPerTest, completionPortThreads);
    }

    /// <summary>
    /// Deletes the directory with the CLI copies and the files of the tests. Runs once after the last test, even if some tests failed.
    /// The earlier runs that were interrupted leave their files there, so the whole directory is deleted.
    /// </summary>
    [AssemblyCleanup]
    public static void DeleteCliRuns() => CliApplication.DeleteRuns();
}
