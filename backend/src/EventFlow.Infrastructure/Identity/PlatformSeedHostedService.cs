using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// Runs <see cref="PlatformSeeder"/> as the API starts. Migrations are never applied on startup, so
/// on a database that is not migrated yet this logs what to do and lets the API start anyway.
/// </summary>
public sealed class PlatformSeedHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PlatformSeedHostedService> _logger;

    public PlatformSeedHostedService(IServiceScopeFactory scopes, ILogger<PlatformSeedHostedService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PlatformSeeder>().SeedAsync(cancellationToken);
        }
#pragma warning disable CA1031 // Seeding must never stop the API from starting; the cause is logged.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _logger.LogError(ex, "Seeding skipped. Is the database migrated? Run scripts/db-migrate.sh, then restart or run the 'seed' command.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
