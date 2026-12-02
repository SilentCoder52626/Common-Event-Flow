using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

/// <summary>Platform settings (FR-ADM-09): the adjustable ones, and the configured ones for reference.</summary>
public sealed class GetPlatformSettingsEndpoint : EndpointWithoutRequest<PlatformSettingsView>
{
    private readonly IPlatformSettingsService _settings;

    public GetPlatformSettingsEndpoint(IPlatformSettingsService settings) => _settings = settings;

    public override void Configure()
    {
        Get("/admin/settings");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Platform settings.";
            s.Description =
                "reservationMinutes and maxPlacesPerUserPerEvent: value in force, configured value, administrator's override (null: " +
                "none) and allowed range. providers: those enabled in configuration, and whether paused. Fees, tax and currencies " +
                "are shown for reference; they are changed in deployment configuration.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await _settings.GetAsync(ct), ct);
}

public sealed class UpdatePlatformSettingsRequest
{
    /// <summary>Null: use the configured value.</summary>
    public int? ReservationMinutes { get; set; }

    /// <summary>Null: use the configured value.</summary>
    public int? MaxPlacesPerUserPerEvent { get; set; }

    /// <summary>Provider codes to pause; empty for none.</summary>
    public List<string> PausedProviders { get; set; } = [];

    public string? Reason { get; set; }
}

public sealed class UpdatePlatformSettingsEndpoint : Endpoint<UpdatePlatformSettingsRequest, PlatformSettingsView>
{
    private readonly IPlatformSettingsService _settings;
    private readonly ICurrentUser _currentUser;

    public UpdatePlatformSettingsEndpoint(IPlatformSettingsService settings, ICurrentUser currentUser)
    {
        _settings = settings;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/admin/settings");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin").ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Change the adjustable settings.";
            s.Description =
                "Send all three: reservationMinutes and maxPlacesPerUserPerEvent (null to follow configuration) and pausedProviders " +
                "(codes of enabled providers; paused ones are not offered for new payments, while payments already started still " +
                "complete and refund). reason (10-500 characters) is required and audited. New values apply to the next booking or " +
                "payment; existing holds keep their expiry. 409 when nothing changes.";
        });
    }

    public override async Task HandleAsync(UpdatePlatformSettingsRequest req, CancellationToken ct) =>
        await Send.OkAsync(await _settings.UpdateAsync(
            _currentUser.RequireUserId(), new PlatformSettingsChange(req.ReservationMinutes, req.MaxPlacesPerUserPerEvent, req.PausedProviders), req.Reason, ct), ct);
}
