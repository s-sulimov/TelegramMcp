namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.IO.Enumeration;
using System.Reflection;

/// <summary>
/// Copies of the built CLI. The first start from a new directory is slow, so the tests share one copy.
/// The copies have no Telegram session file, so a failed mock substitution cannot reach the real account.
/// </summary>
internal static class CliApplication
{
    private const string CliDirectoryMetadataKey = "TelegramMcpCliDirectory";
    private const string SessionFilePattern = "*.session";
    private const string LogsDirectoryName = "logs";
    private const string RunsDirectoryName = "cli-runs";

    private static readonly string RunsDirectory = Path.Combine(AppContext.BaseDirectory, RunsDirectoryName);
    private static readonly Lazy<string> SharedCopy = new(CreateSharedCopy);

    /// <summary>Gets the directory of the copy shared by the tests. The tests must not change its files.</summary>
    internal static string SharedDirectory => SharedCopy.Value;

    /// <summary>Creates a path for a new directory in the test build output.</summary>
    /// <param name="namePrefix">The beginning of the directory name.</param>
    /// <returns>The unique directory path.</returns>
    internal static string CreateRunDirectoryPath(string namePrefix) =>
        Path.Combine(RunsDirectory, $"{namePrefix}-{Guid.NewGuid():N}");

    /// <summary>Copies the built CLI.</summary>
    /// <param name="targetDirectory">The directory to copy to.</param>
    internal static void CopyTo(string targetDirectory)
    {
        var sourceDirectory = GetBuiltCliDirectory();
        foreach (var sourcePath in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, sourcePath);
            if (IsExcludedFromCopy(relativePath))
            {
                continue;
            }

            var targetPath = Path.Combine(targetDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.Copy(sourcePath, targetPath);
        }
    }

    /// <summary>Deletes the files of all test runs, including the earlier runs that were interrupted.</summary>
    internal static void DeleteRuns()
    {
        if (!Directory.Exists(RunsDirectory))
        {
            return;
        }

        Directory.Delete(RunsDirectory, recursive: true);
    }

    private static string CreateSharedCopy()
    {
        var sharedDirectory = CreateRunDirectoryPath("shared");
        CopyTo(sharedDirectory);
        return sharedDirectory;
    }

    private static string GetBuiltCliDirectory() =>
        typeof(CliApplication).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == CliDirectoryMetadataKey)
            .Value
            ?? throw new InvalidOperationException($"The {CliDirectoryMetadataKey} assembly metadata is not set.");

    private static bool IsExcludedFromCopy(string relativePath) =>
        relativePath.StartsWith(LogsDirectoryName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || FileSystemName.MatchesSimpleExpression(SessionFilePattern, Path.GetFileName(relativePath));
}
