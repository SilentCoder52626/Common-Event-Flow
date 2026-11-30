using System.Globalization;
using System.Threading.RateLimiting;
using EventFlow.Api.Infrastructure.Errors;
using EventFlow.Domain.Common.Errors;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EventFlow.Api.Infrastructure.RateLimiting;

public static class RateLimitingSetup
{
    /// <summary>The window is split into this many segments; capacity frees up one segment at a time.</summary>
    public const int SegmentsPerWindow = 6;

    /// <summary>
    /// Sliding windows avoid the burst a fixed window allows at its boundary. Counters live in this
    /// process; with several API instances each enforces its own limit (a shared Redis limiter can
    /// replace this when the API scales out).
    /// </summary>
    public static IServiceCollection AddEventFlowRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = WriteRejectionAsync;

            foreach (var policy in new RateLimitingOptions().All().Select(p => p.Policy))
            {
                limiter.AddPolicy(policy, context => CreatePartition(context, policy));
            }
        });

        return services;
    }

    /// <summary>The partition (client bucket and limits) a request falls into for a policy.</summary>
    public static RateLimitPartition<string> CreatePartition(HttpContext context, string policy)
    {
        var options = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        if (!options.Enabled)
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        var limit = options.For(policy);
        return RateLimitPartition.GetSlidingWindowLimiter(
            PartitionKey(context, policy),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = limit.PermitLimit,
                Window = limit.Window,
                SegmentsPerWindow = SegmentsPerWindow,
                QueueLimit = 0, // reject immediately; never hold requests open
                AutoReplenishment = true,
            });
    }

    /// <summary>
    /// Per-user policies count each signed-in user separately, so people sharing an address (an office,
    /// a mobile network) do not use up each other's allowance. Requests without a user fall back to the
    /// client address.
    /// </summary>
    public static string PartitionKey(HttpContext context, string policy)
    {
        ArgumentNullException.ThrowIfNull(context);
        var user = context.User.FindFirst("sub")?.Value;
        return RateLimitPolicies.PerUser.Contains(policy) && context.User.Identity?.IsAuthenticated == true && !string.IsNullOrEmpty(user)
            ? $"user:{user}"
            : ClientPartitionKey.From(context);
    }

    /// <summary>
    /// Sliding-window leases carry no retry hint, so derive one from the policy that rejected the
    /// request: capacity can return after one window segment.
    /// </summary>
    public static TimeSpan EarliestRetry(HttpContext context)
    {
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        var options = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        var limit = policy is null ? null : options.All().FirstOrDefault(p => p.Policy == policy).Limit;
        return limit is null ? TimeSpan.FromSeconds(60) : limit.Window / SegmentsPerWindow;
    }

    /// <summary>Writes the 429 Problem Details response with a Retry-After header.</summary>
    public static async ValueTask WriteRejectionAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var http = rejected.HttpContext;

        var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) && wait > TimeSpan.Zero
            ? wait
            : EarliestRetry(http);
        var seconds = (int)Math.Ceiling(retryAfter.TotalSeconds);
        http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        http.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(RateLimitingSetup))
            .LogWarning("Rate limit exceeded on {Path}", http.Request.Path);

        var problem = ApiProblems.Create(
            http,
            StatusCodes.Status429TooManyRequests,
            ErrorCodes.RateLimited,
            $"Too many requests. Try again in {seconds} seconds.");
        problem.Extensions["retryAfterSeconds"] = seconds;
        await ApiProblems.WriteAsync(http, problem, cancellationToken);
    }
}
