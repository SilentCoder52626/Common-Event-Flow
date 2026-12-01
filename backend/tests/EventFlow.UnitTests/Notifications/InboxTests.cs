using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using EventFlow.Application.Inventory;
using EventFlow.Application.Notifications;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Notifications;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Notifications;

/// <summary>The in-app inbox (Phase 8.3).</summary>
public sealed class InboxTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new(realOutbox: true);
    private Guid _organizer;
    private Guid _attendee;
    private Guid _eventId;
    private Guid _ticket;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private InboxService Inbox => new(Db, _host.Clock);

    private BookingService Bookings()
    {
        var store = new FakeInventoryCounterStore(Db);
        return new BookingService(Db, _host.Get<IBookingPricingService>(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store, _host.Clock,
            Options.Create(new BookingOptions()), TestTickets.Issuer(Db), _host.Get<BookingNotifications>(), NullLogger<BookingService>.Instance);
    }

    private async Task SetUpAsync(AttendeeDetailsMode? form = null)
    {
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com", name: "Asha Rai")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(title: "Kathmandu Design Sprint", categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticket = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None)).Id;
        if (form is { } mode)
        {
            await _host.Get<IAttendeeFormService>().ReplaceAsync(_organizer, e.Id, new AttendeeFormDetails(mode, []), "0", None);
        }
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
    }

    private async Task<BookingView> BookAsync(IReadOnlyList<AttendeeSubmission>? people = null, int places = 1) =>
        (await Bookings().CreateAsync(_attendee, new CreateBookingCommand(_eventId, $"checkout-inbox-{++_keys:0000}", [new SelectedLine(_ticket, null, places)], people), None)).Booking;

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Booking_news_reaches_the_inbox_of_everyone_with_an_account_linking_into_the_app()
    {
        await SetUpAsync();

        var booking = await BookAsync();

        var mine = await Inbox.ListAsync(_attendee, new PageRequest(), unreadOnly: false, None);
        mine.UnreadCount.Should().Be(1);
        mine.Items.Items.Should().ContainSingle().Which.Should().Match<InboxItemView>(i =>
            i.Type == NotificationTypes.BookingConfirmed && i.Title == "Booking confirmed: Kathmandu Design Sprint"
            && i.Body == "You are booked for Kathmandu Design Sprint." && i.Link == $"/bookings/{booking.Id}" && i.ReadAtUtc == null);

        var theirs = await Inbox.ListAsync(_organizer, new PageRequest(), unreadOnly: false, None);
        theirs.Items.Items.Should().ContainSingle().Which.Link.Should().Be($"/organizer/events/{_eventId}");
    }

    [Fact]
    public async Task Account_emails_and_people_without_accounts_get_no_inbox_entries()
    {
        await SetUpAsync(AttendeeDetailsMode.EveryAttendee);
        await BookAsync(places: 2, people:
        [
            new AttendeeSubmission(0, "Asha Rai", "asha@example.com", null, []),
            new AttendeeSubmission(0, "Bikash Thapa", "bikash@example.com", null, []),
        ]);

        var inApp = await Db.Notifications.AsNoTracking().Where(n => n.Channel == NotificationChannel.InApp).ToListAsync();
        inApp.Select(n => n.UserId).Should().BeEquivalentTo(new Guid?[] { _attendee, _organizer });
        (await Db.Notifications.AsNoTracking().CountAsync(n => n.Type == NotificationTypes.VerifyEmail && n.Channel == NotificationChannel.InApp))
            .Should().Be(0, "a verification link belongs in an email, not the inbox");
        (await Db.Notifications.AsNoTracking().CountAsync(n => n.RecipientAddress == "bikash@example.com")).Should().Be(1, "their email only");
    }

    [Fact]
    public async Task The_inbox_is_newest_first_filters_unread_and_marks_read_once()
    {
        await SetUpAsync();
        var first = await BookAsync();
        _host.Clock.Now += TimeSpan.FromMinutes(5);
        var second = await BookAsync();

        var all = (await Inbox.ListAsync(_attendee, new PageRequest(), false, None)).Items.Items;
        all.Select(i => i.Link).Should().Equal($"/bookings/{second.Id}", $"/bookings/{first.Id}");

        var read = await Inbox.MarkReadAsync(_attendee, all[1].Id, None);
        read.ReadAtUtc.Should().Be(_host.Clock.Now);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        (await Inbox.MarkReadAsync(_attendee, all[1].Id, None)).ReadAtUtc.Should().Be(read.ReadAtUtc, "the first reading is kept");

        var unread = await Inbox.ListAsync(_attendee, new PageRequest(), unreadOnly: true, None);
        unread.Items.Items.Select(i => i.Id).Should().Equal(all[0].Id);
        unread.UnreadCount.Should().Be(1);
        (await Inbox.UnreadCountAsync(_attendee, None)).Should().Be(1);

        (await Inbox.MarkAllReadAsync(_attendee, None)).Should().Be(1);
        (await Inbox.MarkAllReadAsync(_attendee, None)).Should().Be(0);
        (await Inbox.UnreadCountAsync(_attendee, None)).Should().Be(0);
        (await Inbox.UnreadCountAsync(_organizer, None)).Should().Be(2, "marking mine read leaves theirs alone");
    }

    [Fact]
    public async Task Nobody_reads_or_marks_another_persons_notifications()
    {
        await SetUpAsync();
        await BookAsync();
        var theirs = (await Inbox.ListAsync(_organizer, new PageRequest(), false, None)).Items.Items.Single();

        (await RefusedAsync(() => Inbox.MarkReadAsync(_attendee, theirs.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => Inbox.MarkReadAsync(_attendee, Guid.NewGuid(), None))).Code.Should().Be(ErrorCodes.NotFound);
        var emailRow = await Db.Notifications.AsNoTracking().FirstAsync(n => n.UserId == _attendee && n.Channel == NotificationChannel.Email);
        (await RefusedAsync(() => Inbox.MarkReadAsync(_attendee, emailRow.Id, None))).Code.Should().Be(ErrorCodes.NotFound, "emails are not inbox entries");
        (await Inbox.UnreadCountAsync(_organizer, None)).Should().Be(1);
    }

    [Fact]
    public async Task A_new_account_starts_with_an_empty_inbox()
    {
        await _host.SeedAsync();
        var user = await _host.Identity.RegisterAsync(new RegisterUserCommand("Asha Rai", "asha@example.com", IdentityTestHost.ValidPassword), None);

        (await Inbox.ListAsync(user.Id, new PageRequest(), false, None)).Should().Match<InboxPage>(p => p.Items.TotalCount == 0 && p.UnreadCount == 0);
    }
}
