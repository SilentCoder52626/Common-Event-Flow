using EventFlow.Application.Common;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Identity;
using EventFlow.Application.Notifications;
using EventFlow.Infrastructure;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// The real Identity, sign-in and session services with the production policies, over an
/// in-memory database and a controllable clock. Scopes share one database, like separate requests.
/// </summary>
public sealed class IdentityTestHost : IAsyncDisposable
{
    public const string ValidPassword = "Kathmandu2026";

    private readonly ServiceProvider _root;
    private readonly AsyncServiceScope _scope;

    /// <param name="settings">Configuration values added to (or overriding) the defaults.</param>
    /// <param name="realOutbox">Queue emails in the database (the real outbox) instead of handing them to <see cref="Email"/> at once.</param>
    public IdentityTestHost(IDictionary<string, string?>? settings = null, bool realOutbox = false)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = TestJwt.SigningKey,
            ["App:WebBaseUrl"] = "https://events.example.test",
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[key] = value;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<ICurrentUser>(CurrentUser);
        services.AddSingleton<ICorrelationIdAccessor>(new TestCorrelation());
        services.AddAuditTrail();
        var databaseName = Guid.NewGuid().ToString();
        // Same save interceptors as production (audit stamps, concurrency stamps).
        services.AddSaveInterceptors();
        services.AddDbContext<AppDbContext>((sp, o) => o.UseInMemoryDatabase(databaseName).UseSaveInterceptors(sp));
        services.AddDistributedMemoryCache();
        services.AddIdentityServices(configuration);
        services.AddOrganizerServices();
        services.AddSingleton<IEmailSender>(Email);
        services.AddSingleton(TestTickets.Tokens());
        services.AddEventNotifications();
        if (realOutbox)
        {
            services.AddNotifications();
        }
        else
        {
            services.AddScoped<INotificationOutbox, InlineNotificationOutbox>();
        }
        services.AddSingleton<EventFlow.Application.Media.IFileStorage>(new InMemoryFileStorage());

        _root = services.BuildServiceProvider(validateScopes: true);
        _scope = _root.CreateAsyncScope();
    }

    public TestClock Clock { get; } = new(DateTimeOffset.UtcNow);

    public TestEmailSender Email { get; } = new();

    /// <summary>The "signed-in" user for audit attribution; null by default (system).</summary>
    public TestCurrentUser CurrentUser { get; } = new();

    public IServiceProvider Services => _scope.ServiceProvider;

    public IIdentityService Identity => Get<IIdentityService>();

    public ISessionService Sessions => Get<ISessionService>();

    public UserManager<ApplicationUser> Users => Get<UserManager<ApplicationUser>>();

    public AppDbContext Db => Get<AppDbContext>();

    public IUserProfileService Profiles => Get<IUserProfileService>();

    public IRoleAdministration Roles => Get<IRoleAdministration>();

    /// <summary>Applies model seed data (e.g. the Admin role), as the migrations do in SQL Server.</summary>
    public Task SeedAsync() => Db.Database.EnsureCreatedAsync();

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>A separate scope, i.e. a separate request with its own DbContext.</summary>
    public AsyncServiceScope NewScope() => _root.CreateAsyncScope();

    /// <param name="email">Account email.</param>
    /// <param name="password">Account password.</param>
    /// <param name="confirmEmail">Mark the email confirmed, as if the verification link was clicked.</param>
    /// <param name="name">Display name (every test user is "Asha Rai" unless told otherwise).</param>
    public async Task<UserSummary> RegisterAsync(
        string email = "asha@example.com", string password = ValidPassword, bool confirmEmail = true, string name = "  Asha Rai ")
    {
        var summary = await Identity.RegisterAsync(new RegisterUserCommand(name, email, password), CancellationToken.None);
        if (confirmEmail)
        {
            var user = (await Users.FindByIdAsync(summary.Id.ToString()))!;
            user.EmailConfirmed = true;
            await Users.UpdateAsync(user);
        }
        return summary;
    }

    public Task<LoginResult> LoginAsync(
        string email = "asha@example.com", string password = ValidPassword, ClientInfo? client = null) =>
        Identity.LoginAsync(new LoginCommand(email, password, client ?? ClientInfo.Unknown), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _root.DisposeAsync();
    }
}

public sealed class TestCorrelation : ICorrelationIdAccessor
{
    public string? CorrelationId => "test-correlation-id";
}
