using System.Text;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Application.Reporting;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Reporting;
using EventFlow.Infrastructure.Ticketing;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Reporting;

/// <summary>The organizer's attendee list and its CSV export (Phase 9.2).</summary>
public sealed class AttendeeReportTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private AttendeeReportService Reports => new(Db, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(), _host.Clock, NullLogger<AttendeeReportService>.Instance);

    // ---- CSV on its own ---------------------------------------------------------------------------

    [Theory]
    [InlineData("Asha Rai", "Asha Rai")]
    [InlineData("Rai, Asha", "\"Rai, Asha\"")]
    [InlineData("He said \"hi\"", "\"He said \"\"hi\"\"\"")]
    [InlineData("=HYPERLINK(\"https://evil.example\",\"Click\")", "\"'=HYPERLINK(\"\"https://evil.example\"\",\"\"Click\"\")\"")]
    [InlineData("+977 9800000000", "'+977 9800000000")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("line\nbreak", "\"line\nbreak\"")]
    [InlineData("", "")]
    public void Cells_are_quoted_when_needed_and_never_run_as_formulas(string value, string written) =>
        AttendeeCsv.Cell(value).Should().Be(written);

    [Theory]
    [InlineData("true", "Yes")]
    [InlineData("false", "No")]
    [InlineData("[\"Vegan\",\"Halal\"]", "Vegan, Halal")]
    [InlineData("M", "M")]
    [InlineData("[not json", "[not json")]
    public void Answers_read_as_people_wrote_them(string stored, string readable) => AttendeeCsv.Readable(stored).Should().Be(readable);

    [Fact]
    public void The_file_has_a_byte_order_mark_a_header_local_times_and_a_column_per_question()
    {
        var size = Guid.NewGuid();
        var diet = Guid.NewGuid();
        var csv = AttendeeCsv.Write(
            [
                new AttendeeListItem(Guid.NewGuid(), "Bikash Thapa", "bikash@example.com", null, "General", "TK-22ABC-DEF34", IssuedTicketStatus.Valid,
                    new DateTimeOffset(2027, 3, 20, 12, 20, 0, TimeSpan.Zero), Guid.NewGuid(), "EF-7K3M-9QX2", BookingStatus.Confirmed,
                    "Asha Rai", "asha@example.com", new DateTimeOffset(2027, 3, 1, 4, 0, 0, TimeSpan.Zero), [new AttendeeAnswerItem(size, "T-shirt size", "L")]),
            ],
            [(size, "T-shirt size"), (diet, "Diet")],
            "Asia/Kathmandu");

        csv.Take(3).Should().Equal(Encoding.UTF8.GetPreamble());
        var lines = Encoding.UTF8.GetString(csv[3..]).Split("\r\n");
        lines[0].Should().Be("Attendee,Email,Phone,Admission,Ticket code,Ticket status,Checked in at,Booking,Booking status,Booked by,Booked by email,Booked at,T-shirt size,Diet");
        lines[1].Should().Be("Bikash Thapa,bikash@example.com,,General,TK-22ABC-DEF34,Valid,2027-03-20 18:05,EF-7K3M-9QX2,Confirmed,Asha Rai,asha@example.com,2027-03-01 09:45,L,");
        lines[2].Should().BeEmpty();
    }

    // ---- A real event -----------------------------------------------------------------------------

    private sealed record World(Guid Owner, Guid Stranger, Guid EventId, BookingView Pair, BookingView Solo, BookingView Unpaid, BookingView Dropped, Guid SizeQuestion);

    /// <summary>
    /// Every attendee answers "T-shirt size". Pair: Asha books for herself and Bikash (Bikash checked in). Solo: Chandra, booked by
    /// Asha. Unpaid: a VIP place for Dipa waiting for payment. Dropped: Esha's place, cancelled.
    /// </summary>
    private async Task<World> EventAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        var asha = (await _host.RegisterAsync("asha@example.com", name: "Asha Rai")).Id;
        var stranger = (await _host.RegisterAsync("x@example.com", name: "Xavier")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(owner,
            EventDraftTests.Valid(title: "Kathmandu Design Sprint", categoryId: Technology, starts: new DateTime(2027, 3, 20, 18, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() }, None);
        var general = (await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None)).Id;
        var vip = (await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("VIP", price: 500m, quantity: 20), None)).Id;
        var form = await _host.Get<IAttendeeFormService>().ReplaceAsync(owner, e.Id,
            new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee, [AttendeeFormTests.Choice()]), "0", None);
        var size = form.Questions.Single().Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(owner, e.Id, None);

        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, store, _host.Clock, Options.Create(new BookingOptions()),
            TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var registry = new PaymentProviderRegistry([], Options.Create(new PaymentOptions()), new TestHostEnvironment());
        var cancellations = new BookingCancellationService(Db, bookings, inventory, store,
            new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance),
            _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(), _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host),
            NullLogger<BookingCancellationService>.Instance);
        var keys = 0;
        async Task<BookingView> Book(Guid ticket, params (string Name, string Email, string Size)[] people) =>
            (await bookings.CreateAsync(asha, new CreateBookingCommand(e.Id, $"checkout-att-{++keys}", [new SelectedLine(ticket, null, people.Length)],
                people.Select(p => new AttendeeSubmission(0, p.Name, p.Email, null, [new AnswerInput(size, [p.Size])])).ToList()), None)).Booking;

        var pair = await Book(general, ("Asha Rai", "asha@example.com", "M"), ("Bikash Thapa", "bikash@example.com", "L"));
        var solo = await Book(general, ("Chandra Gurung", "chandra@example.com", "S"));
        var unpaid = await Book(vip, ("Dipa Magar", "dipa@example.com", "M"));
        var dropped = await Book(general, ("Esha Karki", "esha@example.com", "S"));
        await cancellations.CancelMineAsync(asha, dropped.Id, null, None);

        var bikash = await (from t in Db.IssuedTickets join a in Db.Attendees on t.AttendeeId equals a.Id where a.FullName == "Bikash Thapa" select t).SingleAsync();
        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 12, 20, 0, TimeSpan.Zero);
        await new CheckInService(Db, _host.Get<IEventAccessGuard>(), store, _host.Get<IAuditTrail>(), _host.Clock, NullLogger<CheckInService>.Instance)
            .CheckInAsync(owner, e.Id, new CheckInInput(null, bikash.PublicCode), None);
        return new World(owner, stranger, e.Id, pair, solo, unpaid, dropped, size);
    }

    private async Task<string[]> NamesAsync(World w, AttendeeQuery query) =>
        (await Reports.ListAsync(w.Owner, w.EventId, query, new PageRequest(1, 50), None)).Attendees.Items.Select(a => a.Name).ToArray();

    [Fact]
    public async Task Confirmed_attendees_are_listed_by_name_with_their_ticket_booking_and_answers()
    {
        var w = await EventAsync();

        var page = await Reports.ListAsync(w.Owner, w.EventId, new AttendeeQuery(), new PageRequest(1, 50), None);

        page.TimeZoneId.Should().Be("Asia/Kathmandu");
        page.Attendees.Items.Select(a => a.Name).Should().Equal("Asha Rai", "Bikash Thapa", "Chandra Gurung");
        var bikash = page.Attendees.Items[1];
        bikash.Should().Match<AttendeeListItem>(a =>
            a.Email == "bikash@example.com" && a.Admission == "General" && a.TicketStatus == IssuedTicketStatus.Valid && a.TicketCode != null
            && a.CheckedInAtUtc == new DateTimeOffset(2027, 3, 20, 12, 20, 0, TimeSpan.Zero) && a.BookingNumber == w.Pair.BookingNumber
            && a.BookingStatus == BookingStatus.Confirmed && a.BookedByName == "Asha Rai" && a.BookedByEmail == "asha@example.com");
        bikash.Answers.Should().ContainSingle().Which.Should().Be(new AttendeeAnswerItem(w.SizeQuestion, "T-shirt size", "L"));
        page.Attendees.Items[2].CheckedInAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Scope_check_in_and_search_narrow_the_list()
    {
        var w = await EventAsync();

        (await NamesAsync(w, new AttendeeQuery(Scope: AttendeeScope.Active))).Should().Equal("Asha Rai", "Bikash Thapa", "Chandra Gurung", "Dipa Magar");
        (await NamesAsync(w, new AttendeeQuery(Scope: AttendeeScope.Cancelled))).Should().Equal("Esha Karki");
        (await NamesAsync(w, new AttendeeQuery(Scope: AttendeeScope.All))).Should().HaveCount(5);
        (await NamesAsync(w, new AttendeeQuery(CheckedIn: true))).Should().Equal("Bikash Thapa");
        (await NamesAsync(w, new AttendeeQuery(CheckedIn: false))).Should().Equal("Asha Rai", "Chandra Gurung");
        (await NamesAsync(w, new AttendeeQuery("Gurung"))).Should().Equal("Chandra Gurung");
        (await NamesAsync(w, new AttendeeQuery("bikash@"))).Should().Equal("Bikash Thapa");
        (await NamesAsync(w, new AttendeeQuery(w.Pair.BookingNumber.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal)))).Should().Equal("Asha Rai", "Bikash Thapa");
        var code = await (from t in Db.IssuedTickets join a in Db.Attendees on t.AttendeeId equals a.Id where a.FullName == "Chandra Gurung" select t.PublicCode).SingleAsync();
        (await NamesAsync(w, new AttendeeQuery(code))).Should().Equal("Chandra Gurung");
        (await NamesAsync(w, new AttendeeQuery("Nobody"))).Should().BeEmpty();
        (await Reports.ListAsync(w.Owner, w.EventId, new AttendeeQuery(), new PageRequest(2, 2), None)).Attendees.Should()
            .Match<PagedResult<AttendeeListItem>>(p => p.TotalCount == 3 && p.Items.Count == 1 && p.Items[0].Name == "Chandra Gurung");
    }

    [Fact]
    public async Task The_export_is_a_csv_of_the_same_rows_and_is_audited()
    {
        var w = await EventAsync();

        var export = await Reports.ExportCsvAsync(w.Owner, w.EventId, new AttendeeQuery(Scope: AttendeeScope.Active), None);

        export.Rows.Should().Be(4);
        export.FileName.Should().MatchRegex(@"^attendees-.+-\d{8}-\d{4}\.csv$");
        var lines = Encoding.UTF8.GetString(export.Content[3..]).TrimEnd().Split("\r\n");
        lines[0].Should().EndWith(",Booked at,T-shirt size");
        lines.Skip(1).Select(l => l.Split(',')[0]).Should().Equal("Asha Rai", "Bikash Thapa", "Chandra Gurung", "Dipa Magar");
        lines[2].Should().Contain(",2027-03-20 18:05,").And.EndWith(",L");

        var audit = await Db.AuditLog.AsNoTracking().SingleAsync(a => a.Action == AuditActions.AttendeesExported);
        audit.EntityId.Should().Be(w.EventId);
        audit.AfterJson.Should().Contain("\"rows\":4").And.Contain("\"scope\":\"Active\"").And.NotContain("bikash@example.com", "the audit records the export, not the data");
    }

    [Fact]
    public async Task Only_the_events_organizer_sees_or_exports_its_attendees()
    {
        var w = await EventAsync();

        var list = async () => await Reports.ListAsync(w.Stranger, w.EventId, new AttendeeQuery(), new PageRequest(), None);
        (await list.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        var export = async () => await Reports.ExportCsvAsync(w.Stranger, w.EventId, new AttendeeQuery(), None);
        (await export.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await Db.AuditLog.AnyAsync(a => a.Action == AuditActions.AttendeesExported)).Should().BeFalse();
    }
}
