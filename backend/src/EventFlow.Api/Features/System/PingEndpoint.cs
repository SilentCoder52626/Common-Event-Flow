using FastEndpoints;

namespace EventFlow.Api.Features.System;

public sealed record PingResponse(string Status, DateTimeOffset ServerTimeUtc);

/// <summary>Anonymous liveness probe used to confirm the API host is running.</summary>
public sealed class PingEndpoint : EndpointWithoutRequest<PingResponse>
{
    private readonly TimeProvider _clock;

    public PingEndpoint(TimeProvider clock) => _clock = clock;

    public override void Configure()
    {
        Get("/ping");
        Description(b => b.WithTags("System"));
        Version(1);
        AllowAnonymous();
        Summary(s => s.Summary = "Returns OK and the current server UTC time.");
    }

    public override Task HandleAsync(CancellationToken ct)
        => Send.OkAsync(new PingResponse("ok", _clock.GetUtcNow()), ct);
}
