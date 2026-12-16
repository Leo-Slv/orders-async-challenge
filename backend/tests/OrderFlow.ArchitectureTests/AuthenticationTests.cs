using System.Reflection;
using NetArchTest.Rules;

namespace OrderFlow.ArchitectureTests;

/// <summary>Who enters the application is a matter of the API alone: orders are processed without users.</summary>
public sealed class AuthenticationTests
{
    private const string AuthModule = "OrderFlow.Core.Modules.Auth";

    [Fact]
    public void Worker_does_not_use_authentication()
    {
        FailuresIn(Types.InAssembly(Assembly.Load("OrderFlow.Worker"))).Should().BeEmpty();
        // Proves that the rule can fail.
        FailuresIn(Types.InAssembly(Assembly.Load("OrderFlow.Api"))).Should().NotBeEmpty();
    }

    [Fact]
    public void Other_modules_do_not_use_authentication()
    {
        var types = Types.InAssembly(Assembly.Load("OrderFlow.Core"))
            .That().DoNotResideInNamespaceStartingWith(AuthModule);

        (types.ShouldNot().HaveDependencyOn(AuthModule).GetResult().FailingTypeNames ?? []).Should().BeEmpty();
    }

    [Theory]
    [InlineData("OrderFlow.Core")]
    [InlineData("OrderFlow.Worker")]
    [InlineData("OrderFlow.Migrator")]
    public void Only_the_api_has_the_packages_of_authentication(string project)
    {
        PackagesOf(project).Should().NotContain(name => IsOfAuthentication(name));
        PackagesOf("OrderFlow.Api").Should().Contain(name => IsOfAuthentication(name));
    }

    private static bool IsOfAuthentication(string package) =>
        package.Contains("Authentication", StringComparison.Ordinal)
        || package.Contains("Identity", StringComparison.Ordinal);

    private static IEnumerable<string> FailuresIn(Types types) => types
        .ShouldNot().HaveDependencyOnAny(AuthModule, "Microsoft.IdentityModel", "Microsoft.AspNetCore.Authentication")
        .GetResult().FailingTypeNames ?? [];

    private static IEnumerable<string> PackagesOf(string project) => ProjectReferenceTests.LoadProject(project)
        .Descendants("PackageReference")
        .Select(reference => reference.Attribute("Include")!.Value);
}
