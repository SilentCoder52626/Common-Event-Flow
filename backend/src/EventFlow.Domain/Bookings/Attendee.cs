namespace EventFlow.Domain.Bookings;

/// <summary>
/// A person attending (FR-ATT-02/03), holding one place of a booking line. Personal data: shown
/// only to the booker, the event's organizer and administrators (FR-ATT-05). Each attendee can
/// later receive their own ticket (Phase 7).
/// </summary>
public sealed class Attendee
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 20;

    private readonly List<AttendeeAnswer> _answers = [];

    private Attendee()
    {
        // for EF Core
    }

    internal Attendee(Guid bookingId, Guid bookingItemId, AttendeeDraft draft, int position, DateTimeOffset now)
    {
        Position = position;
        BookingId = bookingId;
        BookingItemId = bookingItemId;
        UserId = draft.UserId;
        FullName = draft.FullName.Trim();
        Email = draft.Email.Trim();
        Phone = string.IsNullOrWhiteSpace(draft.Phone) ? null : draft.Phone.Trim();
        CreatedAtUtc = now;
        foreach (var answer in draft.Answers ?? [])
        {
            _answers.Add(new AttendeeAnswer(Id, answer));
        }
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid BookingId { get; private set; }

    /// <summary>The line (ticket and/or slot) whose place this attendee holds.</summary>
    public Guid BookingItemId { get; private set; }

    public Guid? UserId { get; private set; }

    /// <summary>Order within the booking, as entered (0-based).</summary>
    public int Position { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Answers to the event's custom questions (none for places held on the booker's behalf).</summary>
    public IReadOnlyList<AttendeeAnswer> Answers => _answers;
}
