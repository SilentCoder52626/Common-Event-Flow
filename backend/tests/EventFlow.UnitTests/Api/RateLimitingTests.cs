using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Api;

public class RateLimitingTests
{
    private static DefaultHttpContext Request(string ip, RateLimitingOptions? options = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Options.Create(options ?? new RateLimitingOptions()))
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services, TraceIdentifier = "trace-9" };
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        context.Request.Path = "/api/v1/auth/login";
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>Builds the limiter exactly as the policy does and fires requests at it.</summary>
    private static List<bool> Fire(string policy, int count, string ip = "198.51.100.7", RateLimitingOptions? options = null)
    {
        var limiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitingSetup.CreatePartition(ctx, policy));
        return Enumerable.Range(0, count).Select(_ => limiter.AttemptAcquire(Request(ip, options)).IsAcquired).ToList();
    }

    // ---- Client partitioning -----------------------------------------------------------------

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]
    [InlineData("2001:db8:1234:5678:aaaa:bbbb:cccc:dddd", "2001:db8:1234:5678::/64")]
    [InlineData("2001:db8:1234:5678::1", "2001:db8:1234:5678::/64")]
    [InlineData("::1", "::/64")]
    public void Clients_are_keyed_by_ipv4_address_or_ipv6_64_prefix(string ip, string expected)
        => ClientPartitionKey.From(IPAddress.Parse(ip)).Should().Be(expected);

    [Fact]
    public void Unknown_remote_address_has_its_own_bucket()
        => ClientPartitionKey.From((IPAddress?)null).Should().Be(ClientPartitionKey.Unknown);

    // ---- Limits ------------------------------------------------------------------------------

    [Fact]
    public void Login_allows_the_configured_number_of_attempts_then_rejects()
    {
        var results = Fire(RateLimitPolicies.Login, 11);

        results.Take(10).Should().AllSatisfy(r => r.Should().BeTrue());
        results[10].Should().BeFalse();
    }

    [Fact]
    public void Each_client_has_its_own_allowance()
    {
        var limiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitingSetup.CreatePartition(ctx, RateLimitPolicies.AccountEmail));
        for (var i = 0; i < 5; i++)
        {
            limiter.AttemptAcquire(Request("198.51.100.1")).IsAcquired.Should().BeTrue();
        }

        limiter.AttemptAcquire(Request("198.51.100.1")).IsAcquired.Should().BeFalse();
        limiter.AttemptAcquire(Request("198.51.100.2")).IsAcquired.Should().BeTrue();
    }

    [Fact]
    public void Ipv6_address_rotation_within_a_64_does_not_escape_the_limit()
    {
        var limiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitingSetup.CreatePartition(ctx, RateLimitPolicies.AccountEmail));

        var results = Enumerable.Range(1, 6)
            .Select(i => limiter.AttemptAcquire(Request($"2001:db8:aa:bb::{i:x}")).IsAcquired)
            .ToList();

        results.Last().Should().BeFalse();
    }

    [Fact]
    public void Limits_follow_configuration_and_can_be_disabled()
    {
        var strict = new RateLimitingOptions { Login = new WindowLimit(2, 60) };
        Fire(RateLimitPolicies.Login, 3, options: strict).Should().Equal(true, true, false);

        var disabled = new RateLimitingOptions { Enabled = false };
        Fire(RateLimitPolicies.Login, 50, options: disabled).Should().AllSatisfy(r => r.Should().BeTrue());
    }

    [Fact]
    public void Every_policy_has_valid_defaults()
    {
        new RateLimitingOptionsValidator().Validate(null, new RateLimitingOptions()).Succeeded.Should().BeTrue();
        new RateLimitingOptions().All().Select(p => p.Policy).Should().OnlyHaveUniqueItems()
            .And.BeEquivalentTo(RateLimitPolicies.Login, RateLimitPolicies.Register, RateLimitPolicies.AccountEmail,
                RateLimitPolicies.AccountToken, RateLimitPolicies.Session, RateLimitPolicies.Uploads, RateLimitPolicies.Bookings, RateLimitPolicies.Webhooks);
    }

    [Fact]
    public void Zero_or_negative_limits_are_rejected_at_startup()
        => new RateLimitingOptionsValidator()
            .Validate(null, new RateLimitingOptions { Register = new WindowLimit(0, 60) })
            .FailureMessage.Should().Contain("Register");

    // ---- Rejection response ------------------------------------------------------------------

    [Fact]
    public async Task Rejection_is_a_429_problem_with_retry_after()
    {
        var context = Request("198.51.100.7");
        using var lease = new RejectedLease(TimeSpan.FromSeconds(12.2));

        await RateLimitingSetup.WriteRejectionAsync(new OnRejectedContext { HttpContext = context, Lease = lease }, CancellationToken.None);

        context.Response.StatusCode.Should().Be(429);
        context.Response.Headers.RetryAfter.ToString().Should().Be("13");
        context.Response.Body.Position = 0;
        var body = JsonDocument.Parse(context.Response.Body).RootElement;
        body.GetProperty("code").GetString().Should().Be(ErrorCodes.RateLimited);
        body.GetProperty("retryAfterSeconds").GetInt32().Should().Be(13);
        body.GetProperty("traceId").GetString().Should().Be("trace-9");
    }

    private sealed class RejectedLease(TimeSpan retryAfter) : RateLimitLease
    {
        public override bool IsAcquired => false;

        public override IEnumerable<string> MetadataNames => [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = metadataName == MetadataName.RetryAfter.Name ? retryAfter : null;
            return metadata is not null;
        }
    }

    [Theory]
    [InlineData(RateLimitPolicies.Login, 10)]          // 60 s window / 6 segments
    [InlineData(RateLimitPolicies.AccountEmail, 150)]  // 900 s window / 6 segments
    public void Retry_hint_comes_from_the_rejecting_policy(string policy, int expectedSeconds)
    {
        var context = Request("198.51.100.7");
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new EnableRateLimitingAttribute(policy)), "test"));

        RateLimitingSetup.EarliestRetry(context).Should().Be(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public void Retry_hint_falls_back_to_a_minute_without_a_policy()
        => RateLimitingSetup.EarliestRetry(Request("198.51.100.7")).Should().Be(TimeSpan.FromSeconds(60));

    // ---- Per-user policies ---------------------------------------------------------------------

    private static DefaultHttpContext SignedIn(string ip, string? userId)
    {
        var context = Request(ip);
        if (userId is not null)
        {
            context.User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", userId)], "Bearer"));
        }
        return context;
    }

    [Fact]
    public void Bookings_are_limited_per_signed_in_user_not_per_address()
    {
        var limiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitingSetup.CreatePartition(ctx, RateLimitPolicies.Bookings));

        // Two people behind the same address each get the full allowance.
        for (var i = 0; i < 10; i++)
        {
            limiter.AttemptAcquire(SignedIn("198.51.100.5", "user-a")).IsAcquired.Should().BeTrue();
        }
        limiter.AttemptAcquire(SignedIn("198.51.100.5", "user-a")).IsAcquired.Should().BeFalse();
        limiter.AttemptAcquire(SignedIn("198.51.100.5", "user-b")).IsAcquired.Should().BeTrue();
        // Changing address does not reset a person's allowance.
        limiter.AttemptAcquire(SignedIn("203.0.113.77", "user-a")).IsAcquired.Should().BeFalse();
    }

    [Theory]
    [InlineData("user-a", RateLimitPolicies.Bookings, "user:user-a")]
    [InlineData(null, RateLimitPolicies.Bookings, "198.51.100.5")]
    [InlineData("user-a", RateLimitPolicies.Login, "198.51.100.5")]
    public void Only_per_user_policies_key_by_user_and_anonymous_requests_fall_back_to_the_address(string? user, string policy, string expected)
        => RateLimitingSetup.PartitionKey(SignedIn("198.51.100.5", user), policy).Should().Be(expected);
}
