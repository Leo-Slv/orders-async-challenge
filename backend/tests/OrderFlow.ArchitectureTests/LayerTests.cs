using System.Reflection;

namespace OrderFlow.ArchitectureTests;

public sealed class LayerTests
{
    private static readonly LayerRules Core = new(Assembly.Load("OrderFlow.Core"), "OrderFlow.Core");

    private static readonly LayerRules Fixture =
        new(typeof(LayerTests).Assembly, "OrderFlow.ArchitectureTests.Fixtures");

    [Fact]
    public void Domain_does_not_depend_on_outer_layers_or_technologies()
    {
        Core.HasTypesIn("Domain").Should().BeTrue("otherwise there would be nothing to verify");
        Core.DomainViolations().Should().BeEmpty();
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_technologies()
    {
        Core.HasTypesIn("Application").Should().BeTrue("otherwise there would be nothing to verify");
        Core.ApplicationViolations().Should().BeEmpty();
    }

    [Fact]
    public void Modules_do_not_access_the_internals_of_other_modules()
    {
        Core.Modules.Should().HaveCountGreaterThan(1, "otherwise there would be no boundary to verify");
        Core.ModuleBoundaryViolations().Should().BeEmpty();
    }

    [Fact]
    public void Shared_does_not_depend_on_modules() => Core.SharedViolations().Should().BeEmpty();

    [Fact]
    public void Rules_detect_violations()
    {
        // Proves the rules can fail.
        Fixture.DomainViolations().Should().ContainSingle().Which.Should().EndWith("DomainUsingInfrastructure");
        Fixture.ApplicationViolations().Should().ContainSingle().Which.Should().EndWith("ApplicationUsingNpgsql");
        Fixture.ModuleBoundaryViolations().Should().ContainSingle().Which.Should().EndWith("BetaUsingAlphaDomain");
        Fixture.SharedViolations().Should().ContainSingle().Which.Should().EndWith("SharedUsingModule");
    }
}
