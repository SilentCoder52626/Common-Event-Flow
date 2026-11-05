using FluentAssertions;

namespace EventFlow.UnitTests.Smoke;

public class SolutionWiringTests
{
    [Fact]
    public void Domain_and_application_assemblies_are_referenced()
    {
        typeof(EventFlow.Domain.AssemblyMarker).Assembly.GetName().Name.Should().Be("EventFlow.Domain");
        typeof(EventFlow.Application.AssemblyMarker).Assembly.GetName().Name.Should().Be("EventFlow.Application");
    }
}
