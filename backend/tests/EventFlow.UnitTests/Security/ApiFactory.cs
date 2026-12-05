using EventFlow.UnitTests.TestDoubles;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace EventFlow.UnitTests.Security;

/// <summary>
/// The real API pipeline in memory, for checks that need no database: routing, authentication,
/// authorization metadata and response headers. It runs from an empty content root, so no local
/// appsettings.json is read and the result is the same on every machine and in CI.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _environment;
    private readonly string _contentRoot = Directory.CreateTempSubdirectory("eventflow-api-").FullName;

    public ApiFactory(string environment = "Development") => _environment = environment;

    /// <summary>Test-only values; nothing here connects anywhere.</summary>
    private static readonly Dictionary<string, string> Settings = new()
    {
        ["ConnectionStrings:Default"] = "Server=localhost,1;Database=unused;User Id=sa;Password=unused;TrustServerCertificate=True;Connect Timeout=1",
        ["ConnectionStrings:Redis"] = "localhost:1,abortConnect=false",
        ["Jwt:Issuer"] = "eventflow-api",
        ["Jwt:Audience"] = "eventflow-web",
        ["Jwt:SigningKey"] = TestJwt.SigningKey,
        ["Tickets:TokenKey"] = TestTickets.Key,
        ["App:WebBaseUrl"] = "https://events.example.test",
        ["Smtp:Host"] = "localhost",
        ["Smtp:Port"] = "1025",
        ["Smtp:Security"] = "None",
        ["Smtp:FromAddress"] = "noreply@events.example.test",
        ["Payments:EnabledProviders:0"] = "simulated",
        ["Jobs:Enabled"] = "false",
        ["Serilog:MinimumLevel:Default"] = "Warning",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseContentRoot(_contentRoot);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureServices(services =>
            services.RemoveAll<IHostedService>().AddSingleton<IHostedService, NoSeeding>()); // no database here
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Directory.Delete(_contentRoot, recursive: true);
    }

    /// <summary>Stands in for the seeder, which would need the database.</summary>
    private sealed class NoSeeding : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
