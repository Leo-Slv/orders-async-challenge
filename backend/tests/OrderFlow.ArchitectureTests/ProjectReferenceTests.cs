using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;

namespace OrderFlow.ArchitectureTests;

/// <summary>
/// Reads the project files because the compiler drops unused references from the assemblies:
/// a forbidden ProjectReference would stay invisible until some code used it.
/// </summary>
public sealed class ProjectReferenceTests
{
    private static readonly string SourceDirectory = Path.Combine(FindSolutionDirectory(), "src");

    public static TheoryData<string, string[]> AllowedReferences => new()
    {
        { "OrderFlow.Core", [] },
        { "OrderFlow.Api", ["OrderFlow.Core"] },
        { "OrderFlow.Worker", ["OrderFlow.Core"] },
        { "OrderFlow.Migrator", ["OrderFlow.Core"] },
    };

    [Fact]
    public void Every_source_project_has_a_reference_rule()
    {
        var projects = Directory
            .EnumerateFiles(SourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension);

        projects.Should().BeEquivalentTo(AllowedReferences.Select(row => row.Data.Item1));
    }

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void Project_references_only_what_is_allowed(string project, string[] allowed)
    {
        var references = LoadProject(project)
            .Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")!.Value.Replace('\\', '/'))
            .Select(Path.GetFileNameWithoutExtension);

        references.Should().BeEquivalentTo(allowed);
    }

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void Assembly_references_only_what_is_allowed(string project, string[] allowed)
    {
        var references = Assembly.Load(project)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith("OrderFlow.", StringComparison.Ordinal));

        references.Should().BeSubsetOf(allowed);
    }

    [Fact]
    public void Core_does_not_reference_AspNetCore()
    {
        var project = LoadProject("OrderFlow.Core");

        project.Root!.Attribute("Sdk")!.Value.Should().Be("Microsoft.NET.Sdk");
        project.Descendants("FrameworkReference").Should().BeEmpty();
        project.Descendants("PackageReference")
            .Select(reference => reference.Attribute("Include")!.Value)
            .Should().NotContain(name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assembly.Load("OrderFlow.Core").GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Should().NotContain(name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Migrator_runs_on_the_base_runtime()
    {
        // The migrate image has no ASP.NET Core. The generated file also reveals a framework
        // that arrives indirectly, through Core or a package.
        var path = Path.Combine(AppContext.BaseDirectory, "OrderFlow.Migrator.runtimeconfig.json");
        using var runtimeConfig = JsonDocument.Parse(File.ReadAllText(path));

        runtimeConfig.RootElement
            .GetProperty("runtimeOptions").GetProperty("framework").GetProperty("name").GetString()
            .Should().Be("Microsoft.NETCore.App");
    }

    internal static XDocument LoadProject(string name) =>
        XDocument.Load(Path.Combine(SourceDirectory, name, $"{name}.csproj"));

    private static string FindSolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OrderFlow.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("OrderFlow.slnx was not found.");
    }
}
