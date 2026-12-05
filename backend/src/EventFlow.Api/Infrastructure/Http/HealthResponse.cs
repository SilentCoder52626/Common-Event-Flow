using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EventFlow.Api.Infrastructure.Http;

/// <summary>
/// Health as JSON for monitoring: the overall status and each check's status and duration, e.g.
/// {"status":"Degraded","checks":[{"name":"jobs","status":"Degraded","description":"...","durationMs":0}]}.
/// Exception details are left out: they can carry connection details.
/// </summary>
public static class HealthResponse
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(report);
        context.Response.ContentType = "application/json";
        var body = new
        {
            status = report.Status.ToString(),
            totalDurationMs = (int)report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Status == HealthStatus.Healthy ? null : e.Value.Description,
                durationMs = (int)e.Value.Duration.TotalMilliseconds,
            }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(body, Json));
    }
}
