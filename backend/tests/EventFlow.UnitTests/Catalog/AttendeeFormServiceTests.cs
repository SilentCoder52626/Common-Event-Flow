using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Bookings;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Catalog;

public sealed class AttendeeFormServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _owner;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IAttendeeFormService Forms => _host.Get<IAttendeeFormService>();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private async Task<OrganizerEventView> EventAsync(bool publish = false)
    {
        await _host.SeedAsync();
        _owner = (await _host.RegisterAsync()).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        var e = await Events.CreateDraftAsync(_owner, EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        await _host.Get<ITicketTypeService>().CreateAsync(_owner, e.Id, TicketTypeTests.Details("General", quantity: 20), None);
        return publish ? await Events.PublishAsync(_owner, e.Id, None) : e;
    }

    private static AttendeeFormDetails Details(AttendeeDetailsMode mode, params QuestionDetails[] questions) => new(mode, questions);

    private Task<AttendeeFormView> ReplaceAsync(Guid eventId, string? version, AttendeeFormDetails details) =>
        Forms.ReplaceAsync(_owner, eventId, details, version, None);

    [Fact]
    public async Task An_event_starts_with_the_default_form_until_it_is_saved()
    {
        var e = await EventAsync();

        var form = await Forms.GetAsync(_owner, e.Id, None);

        form.Should().Match<AttendeeFormView>(f => f.AttendeeDetails == AttendeeDetailsMode.BookerOnly && f.Questions.Count == 0 && f.Version == "0");
    }

    [Fact]
    public async Task Saving_needs_the_last_version_and_moves_it_on()
    {
        var e = await EventAsync();

        var first = await ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.EveryAttendee, AttendeeFormTests.Text("Company")));
        first.Version.Should().NotBe("0");
        var second = await ReplaceAsync(e.Id, first.Version, Details(AttendeeDetailsMode.EveryAttendee, AttendeeFormTests.Text("Company", id: first.Questions[0].Id), AttendeeFormTests.Choice()));
        second.Version.Should().NotBe(first.Version);
        second.Questions.Select(q => q.Label).Should().Equal("Company", "T-shirt size");

        var stale = () => ReplaceAsync(e.Id, first.Version, Details(AttendeeDetailsMode.BookerOnly));
        (await stale.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.StaleVersion);
        var unsavedAgain = () => ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.BookerOnly));
        (await unsavedAgain.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.StaleVersion);
        var missing = () => ReplaceAsync(e.Id, null, Details(AttendeeDetailsMode.BookerOnly));
        (await missing.Should().ThrowAsync<DomainException>()).Which.Errors.Should().ContainKey("version");

        (await Forms.GetAsync(_owner, e.Id, None)).Should().BeEquivalentTo(second);
    }

    [Fact]
    public async Task Editing_the_form_is_audited_and_leaves_the_event_version_alone()
    {
        var e = await EventAsync();

        var form = await ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.EveryAttendee, AttendeeFormTests.Text("Company")));

        (await Events.GetAsync(_owner, e.Id, None)).Version.Should().Be(e.Version);
        var audit = await _host.Get<AppDbContext>().AuditLog.Where(a => a.Action == "event.attendee_form_changed").ToListAsync();
        audit.Should().ContainSingle().Which.AfterJson.Should().Contain("Company");
        form.Questions.Should().ContainSingle();
    }

    [Fact]
    public async Task Removing_an_answered_question_retires_it_and_hides_it_from_bookings()
    {
        var e = await EventAsync(publish: true);
        var form = await ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.BookerOnly, AttendeeFormTests.Text("Company"), AttendeeFormTests.Choice()));
        var company = form.Questions[0];

        // Someone books and answers "Company".
        var db = _host.Get<AppDbContext>();
        var attendees = new[]
        {
            new AttendeeDraft(0, "Asha Rai", "asha@example.com", Answers: [new AnswerDraft(company.Id, company.Label, "Leapfrog")]),
            new AttendeeDraft(0, "Asha Rai", "asha@example.com"),
        };
        db.Bookings.Add(Booking.Create(BookingTests.Draft(attendees: attendees), DateTimeOffset.UtcNow, TimeSpan.FromMinutes(15)).Booking);
        await db.SaveChangesAsync();

        var after = await ReplaceAsync(e.Id, form.Version, Details(AttendeeDetailsMode.BookerOnly, AttendeeFormTests.Choice(id: form.Questions[1].Id)));

        after.Questions.Select(q => q.Label).Should().Equal("T-shirt size");
        after.RetiredQuestions.Should().ContainSingle().Which.Id.Should().Be(company.Id);
        var shown = await _host.Get<IEventDiscoveryService>().GetAttendeeFormAsync(e.Id, None);
        shown.Questions.Select(q => q.Label).Should().Equal("T-shirt size");
    }

    [Fact]
    public async Task The_public_form_is_only_for_published_events()
    {
        var e = await EventAsync();
        await ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.EveryAttendee, AttendeeFormTests.Choice()));

        var draft = () => _host.Get<IEventDiscoveryService>().GetAttendeeFormAsync(e.Id, None);
        (await draft.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.NotFound);

        await Events.PublishAsync(_owner, e.Id, None);
        var shown = await _host.Get<IEventDiscoveryService>().GetAttendeeFormAsync(e.Id, None);
        shown.AttendeeDetails.Should().Be(AttendeeDetailsMode.EveryAttendee);
        shown.Questions.Should().ContainSingle().Which.Options.Should().Equal("S", "M", "L");
    }

    [Fact]
    public async Task A_cancelled_events_form_cannot_change()
    {
        var e = await EventAsync(publish: true);
        await Events.CancelAsync(_owner, e.Id, "The venue is closed for repairs.", None);

        var act = () => ReplaceAsync(e.Id, "0", Details(AttendeeDetailsMode.EveryAttendee));

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.EventNotEditable);
    }
}
