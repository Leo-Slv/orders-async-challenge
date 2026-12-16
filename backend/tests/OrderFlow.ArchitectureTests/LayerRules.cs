using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;

namespace OrderFlow.ArchitectureTests;

/// <summary>Dependency rules for code organized as <c>{root}.Modules.{Module}.{Layer}</c>.</summary>
internal sealed class LayerRules(Assembly assembly, string root)
{
    private static readonly string[] Technologies =
        ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql", "OpenTelemetry", "RabbitMQ"];

    private readonly string _modulesNamespace = $"{root}.Modules";

    public IReadOnlyList<string> Modules { get; } =
    [
        .. assembly.GetTypes()
            .Select(type => Regex.Match(type.Namespace ?? "", $@"^{Regex.Escape(root)}\.Modules\.(\w+)"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .Distinct(),
    ];

    public bool HasTypesIn(string layer) =>
        Modules.Any(module => TypesIn($"{_modulesNamespace}.{module}.{layer}").GetTypes().Any());

    public IReadOnlyList<string> DomainViolations() =>
        LayerViolations("Domain", forbiddenLayers: ["Application", "Infrastructure"]);

    public IReadOnlyList<string> ApplicationViolations() =>
        LayerViolations("Application", forbiddenLayers: ["Infrastructure"]);

    public IReadOnlyList<string> ModuleBoundaryViolations() =>
    [
        .. Modules.SelectMany(module => Violations(
            $"{_modulesNamespace}.{module}",
            Modules.Where(other => other != module).SelectMany(other => new[]
            {
                $"{_modulesNamespace}.{other}.Domain",
                $"{_modulesNamespace}.{other}.Infrastructure",
            }))),
    ];

    public IReadOnlyList<string> SharedViolations() => Violations($"{root}.Shared", [_modulesNamespace]);

    private IReadOnlyList<string> LayerViolations(string layer, string[] forbiddenLayers) =>
    [
        .. Modules.SelectMany(module => Violations(
            $"{_modulesNamespace}.{module}.{layer}",
            forbiddenLayers.Select(forbidden => $"{_modulesNamespace}.{module}.{forbidden}").Concat(Technologies))),
    ];

    private IReadOnlyList<string> Violations(string source, IEnumerable<string> forbidden) =>
        TypesIn(source).ShouldNot().HaveDependencyOnAny([.. forbidden]).GetResult().FailingTypeNames?.ToList() ?? [];

    // The trailing dot boundary keeps "Orders" from matching "OrdersArchive".
    private PredicateList TypesIn(string source) => Types.InAssembly(assembly)
        .That().ResideInNamespaceMatching($@"^{Regex.Escape(source)}(\.|$)");
}
