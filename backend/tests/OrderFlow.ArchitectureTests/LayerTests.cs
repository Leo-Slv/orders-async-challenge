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
        Assert.SkipUnless(Core.HasTypesIn("Domain"), "No module has a Domain layer yet: nothing to verify.");

        Core.DomainViolations().Should().BeEmpty();
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_technologies()
    {
        Assert.SkipUnless(Core.HasTypesIn("Application"), "No module has an Application layer yet: nothing to verify.");

        Core.ApplicationViolations().Should().BeEmpty();
    }

    [Fact]
    public void Modules_do_not_access_the_internals_of_other_modules()
    {
        Assert.SkipUnless(Core.Modules.Count > 1, "Core has a single module: there is no boundary to verify.");

        Core.ModuleBoundaryViolations().Should().BeEmpty();
    }

    [Fact]
    public void Shared_does_not_depend_on_modules() => Core.SharedViolations().Should().BeEmpty();

    [Fact]
    public void Rules_detect_violations()
    {
        // Proves the rules can fail, including those skipped while Core has no types for them.
        Fixture.DomainViolations().Should().ContainSingle().Which.Should().EndWith("DomainUsingInfrastructure");
        Fixture.ApplicationViolations().Should().ContainSingle().Which.Should().EndWith("ApplicationUsingNpgsql");
        Fixture.ModuleBoundaryViolations().Should().ContainSingle().Which.Should().EndWith("BetaUsingAlphaDomain");
        Fixture.SharedViolations().Should().ContainSingle().Which.Should().EndWith("SharedUsingModule");
    }
}
