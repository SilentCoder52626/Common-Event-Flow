using EventFlow.Application.Admin;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Identity;
using EventFlow.Application.Inventory;
using EventFlow.Application.Media;
using EventFlow.Application.Notifications;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Application.Reporting;
using EventFlow.Application.Ticketing;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Authorization;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Media;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Organizers;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Persistence.Interceptors;
using EventFlow.Infrastructure.Reporting;
using EventFlow.Infrastructure.Ticketing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, Identity, token and email services. The host must also register
    /// <see cref="Application.Common.ICurrentUser"/>, <see cref="TimeProvider"/> and authentication.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var sqlConnectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured. Run scripts/dev-setup.sh.");

        var redisConnectionString = configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis is not configured. Run scripts/dev-setup.sh.");

        services.AddPersistence(sqlConnectionString);
        services.AddStackExchangeRedisCache(o =>
        {
            o.Configuration = redisConnectionString;
            o.InstanceName = "eventflow:";
        });
        services.AddIdentityServices(configuration);
        services.AddOrganizerServices();
        services.Configure<CurrencyOptions>(configuration.GetSection(CurrencyOptions.SectionName));
        services.AddValidatedOptions<PricingOptions, PricingOptionsValidator>(configuration, PricingOptions.SectionName);
        services.AddValidatedOptions<BookingOptions, BookingOptionsValidator>(configuration, BookingOptions.SectionName);
        services.AddValidatedOptions<PaymentOptions, PaymentOptionsValidator>(configuration, PaymentOptions.SectionName);
        services.AddValidatedOptions<TicketOptions, TicketOptionsValidator>(configuration, TicketOptions.SectionName);
        services.AddSmtpEmail(configuration);
        services.AddNotifications();
        services.AddEventNotifications();
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        return services;
    }

    public static IServiceCollection AddPersistence(this IServiceCollection services, string sqlConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlConnectionString);
        services.AddAuditTrail();

        services.AddSaveInterceptors();
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseSqlServer(sqlConnectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                // Retries transient faults. Code that opens its own transaction must run it
                // through Database.CreateExecutionStrategy().ExecuteAsync(...) (needed from Phase 3.7).
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            });
            options.UseSaveInterceptors(sp);
        });
        return services;
    }

    /// <summary>
    /// Identity, sign-in, sessions and account tokens. Requires <see cref="AppDbContext"/>, an
    /// <see cref="INotificationOutbox"/> and an <c>IDistributedCache</c> to be registered (unit tests
    /// register in-memory/fake ones).
    /// </summary>
    public static IServiceCollection AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<JwtOptions, JwtOptionsValidator>(configuration, JwtOptions.SectionName);
        services.AddValidatedOptions<UserSessionOptions, UserSessionOptionsValidator>(configuration, UserSessionOptions.SectionName);
        services.AddValidatedOptions<AppUrlOptions, AppUrlOptionsValidator>(configuration, AppUrlOptions.SectionName);
        services.AddOptions<SuperAdminOptions>().Bind(configuration.GetSection(SuperAdminOptions.SectionName));

        // Keys that protect email-confirmation and password-reset tokens. Persisted in the
        // database so links keep working after restarts and on every API instance.
        services.AddDataProtection()
            .SetApplicationName("CommonEventFlow")
            .PersistKeysToDbContext<AppDbContext>();

        services.AddIdentityCore<ApplicationUser>(IdentityPolicy.Apply)
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddTokenProvider<EmailConfirmationTokenProvider>(EmailConfirmationTokenProviderOptions.ProviderName)
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProviderOptions.ProviderName);

        services.AddSingleton<IAccessTokenService, AccessTokenService>();
        services.AddSingleton<AccountLinks>();
        services.AddSingleton<AccountEmailCooldown>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<UserProfileService>();
        services.AddScoped<IUserProfileService>(sp => sp.GetRequiredService<UserProfileService>());
        services.AddScoped<PlatformRoleService>();
        services.AddScoped<PlatformSeeder>();
        services.AddScoped<IRoleAdministration>(sp => sp.GetRequiredService<PlatformRoleService>());
        services.AddScoped<SessionService>();
        services.AddScoped<ISessionService>(sp => sp.GetRequiredService<SessionService>());
        return services;
    }

    /// <summary>Organizer profiles and the event catalog. Requires <see cref="AppDbContext"/>.</summary>
    public static IServiceCollection AddOrganizerServices(this IServiceCollection services)
    {
        services.AddScoped<IOrganizerProfileService, OrganizerProfileService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IOrganizerEventService, OrganizerEventService>();
        services.AddScoped<IEventDiscoveryService, EventDiscoveryService>();
        // Booking prices. Tests (and later coupons) may register their own discount policy first.
        services.TryAddScoped<IDiscountPolicy, NoDiscounts>();
        services.AddScoped<IBookingPricingService, BookingPricingService>();
        services.AddScoped<IFeaturedEventService, FeaturedEventService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IAdminEventService, AdminEventService>();
        services.AddScoped<IAdminBookingService, AdminBookingService>();
        services.AddScoped<IAdminPaymentService, AdminPaymentService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<PlatformSettingsService>();
        services.AddScoped<IPlatformSettings>(sp => sp.GetRequiredService<PlatformSettingsService>());
        services.AddScoped<IPlatformSettingsService>(sp => sp.GetRequiredService<PlatformSettingsService>());

        // Resource-based event authorization (PRD §4.6).
        services.AddAuthorizationCore();
        services.AddSingleton<IAuthorizationHandler, EventAccessHandler>();
        // Platform roles are read from the database per request (scoped: it uses the context).
        services.AddScoped<IAuthorizationHandler, PlatformRoleHandler>();
        services.AddScoped<IEventAccessGuard, EventAccessGuard>();
        services.AddScoped<IEventMediaService, EventMediaService>();
        services.AddScoped<IEventPolicyService, EventPolicyService>();
        services.AddScoped<IAttendeeFormService, AttendeeFormService>();
        services.AddScoped<ITicketTypeService, TicketTypeService>();
        services.AddScoped<ISlotService, SlotService>();
        services.AddScoped<IInventoryReconciliation, InventoryReconciliation>();
        services.AddScoped<IInventoryCounterStore, SqlInventoryCounterStore>();
        services.AddScoped<IInventoryReservationService, InventoryReservationService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IReservationExpiryService, ReservationExpiryService>();
        services.AddScoped<BookingCancellationService>();
        services.AddScoped<IBookingCancellationService>(sp => sp.GetRequiredService<BookingCancellationService>());
        services.AddScoped<IEventCancellationProcessor, EventCancellationProcessor>();
        services.AddScoped<IEventReportService, EventReportService>();
        services.AddScoped<IAttendeeReportService, AttendeeReportService>();
        services.AddSingleton<TicketTokens>();
        services.AddScoped<TicketIssuer>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<ICheckInService, CheckInService>();
        // Payment adapters register themselves as IPaymentProvider (simulated: Phase 6.2, eSewa: 6.5).
        services.AddSingleton<IPaymentProviderRegistry, PaymentProviderRegistry>();
        services.AddSingleton<SimulatedPaymentProvider>();
        services.AddSingleton<IPaymentProvider>(sp => sp.GetRequiredService<SimulatedPaymentProvider>());
        services.AddSingleton<ISimulatedGateway>(sp => sp.GetRequiredService<SimulatedPaymentProvider>());
        services.AddHttpClient(EsewaPaymentProvider.HttpClientName, (sp, client) =>
            client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<PaymentOptions>>().Value.Esewa.TimeoutSeconds));
        services.AddSingleton<IPaymentProvider, EsewaPaymentProvider>();
        services.AddScoped<IRefundService, RefundService>();
        services.AddScoped<IRefundManagementService, RefundManagementService>();
        services.AddScoped<IPaymentProcessor, PaymentProcessor>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IPaymentCallbackHandler, PaymentCallbackHandler>();
        services.AddScoped<IPaymentReconciliation, PaymentReconciliation>();
        services.AddScoped<IEventAvailabilityService, EventAvailabilityService>();
        return services;
    }

    /// <summary>The notification outbox and its sender (FR-NTF-06/07); the sender needs an <see cref="IEmailSender"/>.</summary>
    public static IServiceCollection AddNotifications(this IServiceCollection services)
    {
        services.AddSingleton<NotificationContent>();
        services.AddScoped<INotificationOutbox, NotificationOutbox>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        services.AddScoped<IInboxService, InboxService>();
        return services;
    }

    /// <summary>The booking, payment and event emails (FR-NTF-02..05); needs an INotificationOutbox and TicketTokens.</summary>
    public static IServiceCollection AddEventNotifications(this IServiceCollection services)
    {
        services.AddScoped<BookingNotifications>();
        return services;
    }

    public static IServiceCollection AddSmtpEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<SmtpOptions, SmtpOptionsValidator>(configuration, SmtpOptions.SectionName);
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        return services;
    }

    /// <summary>Audit trail; requires AppDbContext, ICurrentUser, ICorrelationIdAccessor and TimeProvider.</summary>
    public static IServiceCollection AddAuditTrail(this IServiceCollection services)
    {
        services.AddScoped<IAuditTrail, EventFlow.Infrastructure.Audit.AuditTrail>();
        return services;
    }

    /// <summary>Binds a settings section and validates it when the app starts, failing fast.</summary>
    private static void AddValidatedOptions<TOptions, TValidator>(
        this IServiceCollection services, IConfiguration configuration, string sectionName)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        services.AddOptions<TOptions>().Bind(configuration.GetSection(sectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
    }
}
