using EventFlow.Application.Common;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Identity;
using EventFlow.Infrastructure;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Persistence;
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

    public IdentityTestHost(IDictionary<string, string?>? settings = null)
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
        services.AddSingleton<ICurrentUser>(new TestCurrentUser());
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName));
        services.AddIdentityServices(configuration);
        services.AddSingleton<IEmailSender>(Email);

        _root = services.BuildServiceProvider(validateScopes: true);
        _scope = _root.CreateAsyncScope();
    }

    public TestClock Clock { get; } = new(DateTimeOffset.UtcNow);

    public TestEmailSender Email { get; } = new();

    public IServiceProvider Services => _scope.ServiceProvider;

    public IIdentityService Identity => Get<IIdentityService>();

    public ISessionService Sessions => Get<ISessionService>();

    public UserManager<ApplicationUser> Users => Get<UserManager<ApplicationUser>>();

    public AppDbContext Db => Get<AppDbContext>();

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>A separate scope, i.e. a separate request with its own DbContext.</summary>
    public AsyncServiceScope NewScope() => _root.CreateAsyncScope();

    /// <param name="email">Account email.</param>
    /// <param name="password">Account password.</param>
    /// <param name="confirmEmail">Mark the email confirmed, as if the verification link was clicked.</param>
    public async Task<UserSummary> RegisterAsync(
        string email = "asha@example.com", string password = ValidPassword, bool confirmEmail = true)
    {
        var summary = await Identity.RegisterAsync(new RegisterUserCommand("  Asha Rai ", email, password), CancellationToken.None);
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
