// Deliberate violations, used only to prove that LayerRules detects them.

namespace OrderFlow.ArchitectureTests.Fixtures.Modules.Alpha.Domain
{
    internal sealed class DomainUsingInfrastructure
    {
        public Infrastructure.AlphaRepository? Repository { get; set; }
    }
}

namespace OrderFlow.ArchitectureTests.Fixtures.Modules.Alpha.Application
{
    internal sealed class ApplicationUsingNpgsql
    {
        public Npgsql.NpgsqlConnection? Connection { get; set; }
    }
}

namespace OrderFlow.ArchitectureTests.Fixtures.Modules.Alpha.Infrastructure
{
    internal sealed class AlphaRepository;
}

namespace OrderFlow.ArchitectureTests.Fixtures.Modules.Beta
{
    internal sealed class BetaUsingAlphaDomain
    {
        public Alpha.Domain.DomainUsingInfrastructure? Value { get; set; }
    }
}

namespace OrderFlow.ArchitectureTests.Fixtures.Shared
{
    internal sealed class SharedUsingModule
    {
        public Modules.Alpha.Infrastructure.AlphaRepository? Repository { get; set; }
    }
}
