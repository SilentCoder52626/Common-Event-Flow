using EventFlow.Domain.Common;

namespace EventFlow.Infrastructure.Admin;

/// <summary>
/// The administrators' values for the adjustable platform settings (FR-ADM-09): a single row. A null
/// value means "as configured".
/// </summary>
public sealed class PlatformSettingsRecord : IConcurrencyStamped
{
    public const int SingletonId = 1;
    public const int PausedProvidersMaxLength = 200;

    /// <summary>The audit log's entity id for platform settings (there is only one set).</summary>
    public static readonly Guid AuditEntityId = Guid.Parse("5e771465-0000-4000-8000-000000000001");

    public int Id { get; set; } = SingletonId;

    public int? ReservationMinutes { get; set; }

    public int? MaxPlacesPerUserPerEvent { get; set; }

    /// <summary>Paused provider codes, comma-separated, e.g. "esewa".</summary>
    public string PausedProviders { get; set; } = string.Empty;

    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public Guid? UpdatedByUserId { get; set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    public IReadOnlySet<string> PausedProviderCodes() =>
        PausedProviders.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
}
