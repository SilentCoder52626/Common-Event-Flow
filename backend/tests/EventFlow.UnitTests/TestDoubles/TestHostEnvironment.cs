using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>A host environment with a settable name (Development by default).</summary>
public sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Development";

    public string ApplicationName { get; set; } = "EventFlow.Api";

    public string ContentRootPath { get; set; } = ".";

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
