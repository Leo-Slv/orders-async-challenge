using System.Diagnostics;
using System.Reflection;

namespace OrderFlow.IntegrationTests.Migrator;

/// <summary>Runs the real executable: its exit code is what Compose depends on.</summary>
internal static class MigratorProcess
{
    private static readonly string AssemblyPath = Path.GetFullPath(
        typeof(MigratorProcess).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(metadata => metadata.Key == "MigratorPath")
            .Value!
            .Replace('\\', Path.DirectorySeparatorChar));

    public static async Task<(int ExitCode, string Output)> RunAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("dotnet", [AssemblyPath])
        {
            WorkingDirectory = Path.GetDirectoryName(AssemblyPath),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["ConnectionStrings__OrderFlow"] = connectionString;

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).WaitAsync(TimeSpan.FromMinutes(1), cancellationToken);
        }
        catch
        {
            process.Kill();
            throw;
        }

        return (process.ExitCode, await output + await error);
    }
}
