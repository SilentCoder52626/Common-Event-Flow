using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Api.Infrastructure.Http;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.UnitTests.Security;

/// <summary>
/// The security pass (Phase 10.2) pinned down: who may call what, how tokens are judged, the headers
/// every response carries, and what logs may contain. Runs the real pipeline in memory, no database.
/// </summary>
public sealed class ApiSecurityTests : IClassFixture<ApiSecurityTests.DevelopmentApi>
{
    private readonly ApiFactory _api;

    public ApiSecurityTests(DevelopmentApi api) => _api = api.Factory;

    public sealed class DevelopmentApi : IAsyncLifetime
    {
        public ApiFactory Factory { get; } = new();

        public Task InitializeAsync()
        {
            Factory.CreateClient().Dispose(); // build the host once for the class
            return Task.CompletedTask;
        }

        public async Task DisposeAsync() => await Factory.DisposeAsync();
    }

    private sealed record Route(string Method, string Pattern, bool Anonymous, IReadOnlyList<string> Policies, bool Authorized);

    private List<Route> Routes() =>
        _api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]).Select(m => new Route(
                m, e.RoutePattern.RawText!,
                e.Metadata.GetMetadata<IAllowAnonymous>() is not null,
                e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).OfType<string>().ToList(),
                e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any())))
            .ToList();

    // ---- Who may call what (IDOR starts here: nothing private is reachable without a user) ---------

    /// <summary>
    /// Everything a visitor needs without an account, and nothing else. Adding an endpoint here is a
    /// deliberate decision: it must return only public data (published events, public profiles).
    /// </summary>
    private static readonly string[] OpenToEveryone =
    [
        "POST /api/v1/auth/forgot-password", "POST /api/v1/auth/login", "POST /api/v1/auth/logout", "POST /api/v1/auth/refresh",
        "POST /api/v1/auth/register", "POST /api/v1/auth/resend-verification", "POST /api/v1/auth/reset-password",
        "POST /api/v1/auth/verify-email",
        "GET /api/v1/categories", "GET /api/v1/currencies", "GET /api/v1/ping",
        "GET /api/v1/events", "GET /api/v1/events/featured", "GET /api/v1/events/popular", "GET /api/v1/events/upcoming",
        "GET /api/v1/events/{slug}", "GET /api/v1/events/{eventId:guid}/attendee-form", "GET /api/v1/events/{eventId:guid}/availability",
        "POST /api/v1/events/{eventId:guid}/quote",
        "GET /api/v1/organizers/{organizerId:guid}", "GET /api/v1/organizers/{organizerId:guid}/events",
        "GET /api/v1/media/{**key}",
        "GET /api/v1/payments/methods",
        // Providers call these, signing what they send; nothing is believed until checked with the provider.
        "GET /api/v1/payments/return/{provider}/{reference}", "GET /api/v1/payments/return/{provider}/{reference}/failed",
        "POST /api/v1/payments/webhooks/{provider}",
    ];

    [Fact]
    public void Only_the_listed_endpoints_are_open_to_anonymous_callers() =>
        Routes().Where(r => r.Anonymous).Select(r => $"{r.Method} {r.Pattern}").Should().BeEquivalentTo(OpenToEveryone);

    [Fact]
    public void Every_other_endpoint_needs_a_signed_in_user()
    {
        var routes = Routes();
        routes.Should().HaveCountGreaterThan(100, "the inventory must actually find the endpoints");
        routes.Where(r => !r.Anonymous).Should().OnlyContain(r => r.Authorized, "secure by default: no endpoint is open by omission");
    }

    [Fact]
    public void Admin_routes_need_the_admin_policy_and_role_changes_need_a_super_admin()
    {
        var admin = Routes().Where(r => r.Pattern.StartsWith("/api/v1/admin/", StringComparison.Ordinal)).ToList();

        admin.Should().HaveCountGreaterThan(20);
        admin.Should().OnlyContain(r => !r.Anonymous && (r.Policies.Contains(AuthorizationPolicies.Admin) || r.Policies.Contains(AuthorizationPolicies.SuperAdmin)));
        admin.Single(r => r.Pattern.EndsWith("/role", StringComparison.Ordinal)).Policies.Should().Contain(AuthorizationPolicies.SuperAdmin);
        Routes().Where(r => r.Policies.Contains(AuthorizationPolicies.Admin) || r.Policies.Contains(AuthorizationPolicies.SuperAdmin))
            .Should().OnlyContain(r => r.Pattern.StartsWith("/api/v1/admin/", StringComparison.Ordinal), "admin powers live under /admin only");
    }

    // ---- Tokens --------------------------------------------------------------------------------------

    private static string Token(
        string key = TestJwt.SigningKey, string audience = "eventflow-web", DateTime? expires = null)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "eventflow-api",
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", "Admin")]),
            NotBefore = (expires ?? now.AddMinutes(10)).AddMinutes(-20),
            IssuedAt = (expires ?? now.AddMinutes(10)).AddMinutes(-20),
            Expires = expires ?? now.AddMinutes(10),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(key)), SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>A token whose header says "alg: none" and that carries no signature at all.</summary>
    private static string Unsigned()
    {
        static string B64(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        return $"{B64("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{B64($"{{\"sub\":\"{Guid.NewGuid()}\",\"role\":\"Admin\",\"iss\":\"eventflow-api\",\"aud\":\"eventflow-web\",\"exp\":{exp}}}")}.";
    }

    public static TheoryData<string, string> BadTokens()
    {
        var otherKey = Convert.ToBase64String(Encoding.UTF8.GetBytes("another-signing-key-that-is-long-enough-for-hs256!!"));
        return new()
        {
            { "no token", "" },
            { "signed with another key", Token(otherKey) },
            { "unsigned (alg none)", Unsigned() },
            { "expired", Token(expires: DateTime.UtcNow.AddMinutes(-5)) },
            { "for another audience", Token(audience: "someone-else") },
            { "garbage", "not.a.token" },
        };
    }

    [Theory]
    [MemberData(nameof(BadTokens))]
    public async Task Protected_and_admin_endpoints_refuse_bad_tokens(string _, string token)
    {
        using var client = _api.CreateClient();
        foreach (var path in new[] { "/api/v1/users/me", "/api/v1/admin/users", "/api/v1/bookings" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (token.Length > 0)
            {
                request.Headers.Authorization = new("Bearer", token);
            }
            using var response = await client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, path);
        }
    }

    // ---- Headers -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/api/v1/users/me", HttpStatusCode.Unauthorized)]
    [InlineData("/api/v1/no-such-thing", HttpStatusCode.NotFound)]
    public async Task Every_response_carries_the_security_headers(string path, HttpStatusCode status)
    {
        using var client = _api.CreateClient();
        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(status);
        var h = response.Headers;
        h.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        h.GetValues("X-Frame-Options").Should().Equal("DENY");
        h.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        h.GetValues("Content-Security-Policy").Should().Equal(SecurityHeadersMiddleware.ApiContentSecurityPolicy);
        h.GetValues("Cross-Origin-Opener-Policy").Should().Equal("same-origin");
        h.CacheControl!.NoStore.Should().BeTrue("account data never sits in a cache");
        h.Contains("Server").Should().BeFalse("the server does not advertise itself");
    }

    [Fact]
    public async Task Health_is_json_naming_each_check_without_error_details()
    {
        using var client = _api.CreateClient();
        using var response = await client.GetAsync("/health/live");

        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"status\":\"Healthy\"").And.Contain("\"checks\":[]");
    }

    [Fact]
    public async Task The_api_docs_are_served_in_development_with_their_own_policy()
    {
        using var client = _api.CreateClient();
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("Content-Security-Policy").Should().Equal(SecurityHeadersMiddleware.DocsContentSecurityPolicy);
    }

    [Fact]
    public async Task Production_hides_the_api_docs_and_tells_browsers_to_insist_on_https()
    {
        await using var production = new ApiFactory("Production");
        using var client = production.CreateClient(new() { BaseAddress = new Uri("https://api.events.example.test") });

        (await client.GetAsync("/swagger/v1/swagger.json")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var health = await client.GetAsync("/health/live");
        health.Headers.GetValues("Strict-Transport-Security").Single().Should().Contain("max-age=31536000").And.Contain("includeSubDomains");
    }

    // ---- Logs ----------------------------------------------------------------------------------------

    private static readonly Regex LogCall = new(@"\.Log(Trace|Debug|Information|Warning|Error|Critical)\((?<args>[^;]*);", RegexOptions.Singleline);

    /// <summary>Placeholders that would put a secret or a whole object into the logs.</summary>
    private static readonly Regex Forbidden = new(
        @"\{(@|\$)|\{[A-Za-z]*(Password|Token|Secret|Signature|SigningKey|ApiKey|Authorization|Cookie|Otp)[A-Za-z]*\}", RegexOptions.IgnoreCase);

    [Fact]
    public void No_log_statement_can_write_a_password_token_secret_or_a_whole_object()
    {
        var src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src"));
        var files = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains("Migrations", StringComparison.Ordinal))
            .ToList();
        files.Should().HaveCountGreaterThan(100, "the scan must actually find the source");

        var offending = files
            .SelectMany(f => LogCall.Matches(File.ReadAllText(f)).Select(m => (File: Path.GetFileName(f), Call: m.Groups["args"].Value)))
            .Where(x => Forbidden.IsMatch(x.Call))
            .Select(x => $"{x.File}: {x.Call.Trim()[..Math.Min(120, x.Call.Trim().Length)]}")
            .ToList();
        offending.Should().BeEmpty("log only ids and outcomes; secrets and objects stay out (PRD §10)");
    }
}
