using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace EventFlow.UnitTests.Infrastructure;

/// <summary>Checks the EF model mapping. Builds the SQL Server model without connecting to a database.</summary>
public class AppDbContextModelTests
{
    private static IModel BuildModel()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused;")
            .Options;
        using var db = new AppDbContext(options);
        return db.GetService<IDesignTimeModel>().Model;
    }

    [Fact]
    public void Every_table_lives_in_its_module_schema()
    {
        var model = BuildModel();

        model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null)
            .Select(e => $"{e.GetSchema()}.{e.GetTableName()}")
            .Distinct() // owned JSON types (social links) share their owner's table
            .Should().BeEquivalentTo(
                "identity.Users", "identity.Roles", "identity.UserRoles", "identity.UserClaims",
                "identity.UserLogins", "identity.RoleClaims", "identity.UserTokens",
                "identity.UserSessions", "identity.RefreshTokens", "identity.DataProtectionKeys",
                "organizers.OrganizerProfiles",
                "catalog.EventCategories", "catalog.Events", "catalog.EventVenues", "catalog.EventOnlineAccess",
                "catalog.EventMedia", "catalog.EventPolicies", "catalog.FeaturedEvents", "catalog.AttendeeForms", "catalog.AttendeeQuestions",
                "audit.AuditLog", "inventory.TicketTypes", "inventory.EventSlots", "inventory.InventoryLedger",
                "bookings.Bookings", "bookings.BookingItems", "bookings.Attendees", "bookings.BookingStatusHistory", "bookings.AttendeeAnswers",
                "payments.Payments", "payments.PaymentAttempts", "payments.PaymentCallbackLog", "payments.Refunds",
                "ticketing.IssuedTickets", "ticketing.CheckIns",
                "notifications.Notifications", "notifications.NotificationDeliveryAttempts",
                "platform.Settings");
    }

    [Fact]
    public void Platform_settings_are_one_row_guarded_against_simultaneous_saves()
    {
        var settings = BuildModel().FindEntityType(typeof(PlatformSettingsRecord))!;

        settings.GetCheckConstraints().Should().ContainSingle().Which.Sql.Should().Be("[Id] = 1");
        settings.FindProperty(nameof(PlatformSettingsRecord.ConcurrencyStamp))!.IsConcurrencyToken.Should().BeTrue();
        settings.FindProperty(nameof(PlatformSettingsRecord.Id))!.ValueGenerated.Should().Be(ValueGenerated.Never);
    }

    [Fact]
    public void Normalized_email_has_a_unique_index()
    {
        var user = BuildModel().FindEntityType(typeof(ApplicationUser))!;

        var emailIndexes = user.GetIndexes()
            .Where(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(ApplicationUser.NormalizedEmail)]))
            .ToList();

        emailIndexes.Should().ContainSingle().Which.IsUnique.Should().BeTrue();
    }

    [Fact]
    public void Enums_are_stored_as_bounded_strings()
    {
        var status = BuildModel().FindEntityType(typeof(ApplicationUser))!
            .FindProperty(nameof(ApplicationUser.Status))!;

        status.GetProviderClrType().Should().Be(typeof(string));
        status.GetMaxLength().Should().Be(50);
    }

    [Fact]
    public void User_name_is_required_and_bounded()
    {
        var name = BuildModel().FindEntityType(typeof(ApplicationUser))!
            .FindProperty(nameof(ApplicationUser.Name))!;

        name.IsNullable.Should().BeFalse();
        name.GetMaxLength().Should().Be(200);
    }

    [Fact]
    public void Model_has_no_pending_changes_against_the_latest_migration()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused;")
            .Options;
        using var db = new AppDbContext(options);

        db.Database.HasPendingModelChanges().Should().BeFalse(
            "every model change must ship with a migration (run dotnet ef migrations add)");
    }

    [Fact]
    public void Every_platform_role_is_seeded_with_a_stable_id()
    {
        var seeds = BuildModel().FindEntityType(typeof(ApplicationRole))!.GetSeedData()
            .ToDictionary(s => (string)s[nameof(ApplicationRole.Name)]!, s => ((Guid)s[nameof(ApplicationRole.Id)]!, (string)s[nameof(ApplicationRole.NormalizedName)]!));

        seeds.Should().BeEquivalentTo(new Dictionary<string, (Guid, string)>
        {
            [EventFlow.Domain.Identity.PlatformRoles.Admin] = (new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a01"), "ADMIN"),
            [EventFlow.Domain.Identity.PlatformRoles.User] = (new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a02"), "USER"),
            [EventFlow.Domain.Identity.PlatformRoles.SuperAdmin] = (new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a03"), "SUPERADMIN"),
        });
    }

    [Fact]
    public void Organizer_profiles_are_one_per_user_and_never_cascade_deleted()
    {
        var profile = BuildModel().FindEntityType(typeof(EventFlow.Domain.Organizers.OrganizerProfile))!;

        profile.GetIndexes().Should().ContainSingle(i => i.IsUnique && i.Properties.Single().Name == "UserId");
        profile.GetForeignKeys().Single().DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
    }

    [Fact]
    public void Events_have_database_guards_and_a_concurrency_token()
    {
        var events = BuildModel().FindEntityType(typeof(EventFlow.Domain.Catalog.Event))!;

        events.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            "CK_Events_EndsAfterStart", "CK_Events_CapacityPositive", "CK_Events_CountersNotNegative", "CK_Events_NoOversell");
        events.FindProperty("ConcurrencyStamp")!.IsConcurrencyToken.Should().BeTrue();
        events.FindProperty("RowVersion").Should().BeNull("replaced by the application-managed stamp");
        events.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Single().Name == "Slug");
        events.GetForeignKeys().Should().HaveCount(2).And.OnlyContain(fk => fk.DeleteBehavior == DeleteBehavior.Restrict);
    }

    [Theory]
    [InlineData(typeof(EventFlow.Domain.Catalog.Event), "Events", "[Capacity] IS NULL OR [ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]")]
    [InlineData(typeof(EventFlow.Domain.Inventory.TicketType), "TicketTypes", "[ReservedQuantity] + [ConfirmedQuantity] <= [AllocatedQuantity]")]
    [InlineData(typeof(EventFlow.Domain.Inventory.EventSlot), "EventSlots", "[ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]")]
    public void Inventory_counters_can_never_go_negative_or_oversell(Type entity, string table, string noOversell)
    {
        var type = BuildModel().FindEntityType(entity)!;
        var checks = type.GetCheckConstraints().ToDictionary(c => c.Name!, c => c.Sql);

        checks[$"CK_{table}_CountersNotNegative"].Should().Be("[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");
        checks[$"CK_{table}_NoOversell"].Should().Be(noOversell);
        type.FindProperty("ReservedQuantity")!.IsConcurrencyToken.Should().BeFalse("bookings must not change the editable version");
    }

    [Fact]
    public void Ledger_rows_are_guarded_and_never_cascade_away()
    {
        var ledger = BuildModel().FindEntityType(typeof(EventFlow.Domain.Inventory.InventoryLedgerEntry))!;

        ledger.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            "CK_InventoryLedger_QuantityPositive", "CK_InventoryLedger_ScopeMatchesItem");
        ledger.GetForeignKeys().Should().HaveCount(3).And.OnlyContain(fk => fk.DeleteBehavior == DeleteBehavior.Restrict);
        ledger.FindProperty("ItemId").Should().BeNull("derived from the scope, not stored");
    }

    [Fact]
    public void Bookings_are_unique_per_number_and_per_client_request_and_never_cascade_away()
    {
        var model = BuildModel();
        var booking = model.FindEntityType(typeof(EventFlow.Domain.Bookings.Booking))!;

        booking.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Single().Name == "PublicBookingNumber");
        booking.GetIndexes().Should().Contain(i => i.IsUnique
            && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "UserId", "IdempotencyKey" }));
        booking.GetIndexes().Single(i => i.GetDatabaseName() == "IX_Bookings_PendingExpiry")
            .GetFilter().Should().Be("[Status] = 'PendingPayment'");
        booking.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            "CK_Bookings_AmountsNotNegative", "CK_Bookings_TotalAddsUp", "CK_Bookings_PendingHasExpiry");
        booking.FindProperty("ConcurrencyStamp")!.IsConcurrencyToken.Should().BeTrue();
        booking.GetForeignKeys().Should().OnlyContain(fk => fk.DeleteBehavior == DeleteBehavior.Restrict, "users and events are never deleted from under a booking");

        var history = model.FindEntityType(typeof(EventFlow.Domain.Bookings.BookingStatusChange))!;
        history.GetForeignKeys().Single().DeleteBehavior.Should().Be(DeleteBehavior.Restrict, "history is evidence");

        var items = model.FindEntityType(typeof(EventFlow.Domain.Bookings.BookingItem))!;
        items.GetForeignKeys().Where(fk => fk.PrincipalEntityType.ClrType != typeof(EventFlow.Domain.Bookings.Booking))
            .Should().HaveCount(2).And.OnlyContain(fk => fk.DeleteBehavior == DeleteBehavior.Restrict, "sold tickets and slots cannot be deleted");
        items.GetCheckConstraints().Select(c => c.Name).Should().Contain(["CK_BookingItems_TicketOrSlot", "CK_BookingItems_LineTotal"]);
    }

    [Fact]
    public void Payments_are_unique_by_reference_and_provider_transaction_and_one_open_per_booking()
    {
        var payment = BuildModel().FindEntityType(typeof(EventFlow.Domain.Payments.Payment))!;
        var indexes = payment.GetIndexes().ToList();

        indexes.Should().Contain(i => i.IsUnique && i.Properties.Single().Name == "MerchantReference");
        indexes.Single(i => i.Properties.Select(p => p.Name).SequenceEqual(new[] { "Provider", "ProviderTransactionId" }))
            .Should().Match<Microsoft.EntityFrameworkCore.Metadata.IIndex>(i => i.IsUnique && i.GetFilter() == "[ProviderTransactionId] IS NOT NULL");
        indexes.Single(i => i.GetDatabaseName() == "IX_Payments_OneOpenPerBooking")
            .Should().Match<Microsoft.EntityFrameworkCore.Metadata.IIndex>(i => i.IsUnique && i.GetFilter() == "[Status] IN ('Initiated', 'Pending', 'VerificationFailed')");
        payment.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo("CK_Payments_AmountPositive", "CK_Payments_RefundedWithinAmount");
        payment.FindProperty("ConcurrencyStamp")!.IsConcurrencyToken.Should().BeTrue();
        payment.GetForeignKeys().Single().DeleteBehavior.Should().Be(DeleteBehavior.Restrict, "a booking's payments are evidence");
    }
}
