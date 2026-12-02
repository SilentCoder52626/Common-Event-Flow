using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Notifications;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Audit;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the modular monolith. Each module keeps its tables in its own
/// SQL schema (identity, catalog, booking, ...) and its mappings in
/// <c>Persistence/Configurations/&lt;Module&gt;</c>.
/// </summary>
public sealed class AppDbContext
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IDataProtectionKeyContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<OrganizerProfile> OrganizerProfiles => Set<OrganizerProfile>();

    public DbSet<EventCategory> EventCategories => Set<EventCategory>();

    public DbSet<Event> Events => Set<Event>();

    public DbSet<EventMedia> EventMedia => Set<EventMedia>();

    public DbSet<EventPolicy> EventPolicies => Set<EventPolicy>();

    public DbSet<FeaturedEvent> FeaturedEvents => Set<FeaturedEvent>();

    public DbSet<AttendeeForm> AttendeeForms => Set<AttendeeForm>();

    public DbSet<AttendeeQuestion> AttendeeQuestions => Set<AttendeeQuestion>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<PlatformSettingsRecord> PlatformSettings => Set<PlatformSettingsRecord>();

    public DbSet<Booking> Bookings => Set<Booking>();

    public DbSet<BookingItem> BookingItems => Set<BookingItem>();

    public DbSet<Attendee> Attendees => Set<Attendee>();

    public DbSet<BookingStatusChange> BookingStatusHistory => Set<BookingStatusChange>();

    public DbSet<AttendeeAnswer> AttendeeAnswers => Set<AttendeeAnswer>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();

    public DbSet<PaymentCallbackLog> PaymentCallbackLog => Set<PaymentCallbackLog>();

    public DbSet<Refund> Refunds => Set<Refund>();

    public DbSet<IssuedTicket> IssuedTickets => Set<IssuedTicket>();

    public DbSet<CheckIn> CheckIns => Set<CheckIn>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationDeliveryAttempt> NotificationDeliveryAttempts => Set<NotificationDeliveryAttempt>();

    public DbSet<TicketType> TicketTypes => Set<TicketType>();

    public DbSet<EventSlot> EventSlots => Set<EventSlot>();

    public DbSet<InventoryLedgerEntry> InventoryLedger => Set<InventoryLedgerEntry>();

    /// <summary>
    /// Data-protection keys (they sign email-confirmation and password-reset tokens). Stored in the
    /// database so tokens stay valid across restarts and every API instance shares the same keys.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity's own mappings first, then ours override them.
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as readable strings so data stays meaningful if enum order changes.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(50);

        // Money and quantities. Currency-specific rounding is applied in the domain, not here.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }
}
