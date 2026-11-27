namespace EventFlow.Domain.Bookings;

/// <summary>
/// Everything needed to create a booking, already priced by the server (FR-BKG-15: nothing here
/// comes from the client unchecked). Lines and attendees are validated by <see cref="Booking.Create"/>.
/// StartsAtUtc is when the booked service starts (the earliest slot, or the event): cancellation
/// deadlines count back from it.
/// </summary>
public sealed record BookingDraft(
    Guid UserId,
    Guid EventId,
    string CurrencyCode,
    string IdempotencyKey,
    DateTimeOffset StartsAtUtc,
    BookingPolicy Policy,
    IReadOnlyList<BookingLineDraft> Lines,
    IReadOnlyList<AttendeeDraft> Attendees,
    decimal DiscountAmount = 0m,
    decimal FeeAmount = 0m,
    decimal TaxAmount = 0m);

/// <summary>
/// One line: a ticket type, a slot, or a ticket together with a slot (PRD §5.4). Description is
/// what was bought as shown at booking time, e.g. "General · Workshop A, 20 Mar 18:00".
/// </summary>
public sealed record BookingLineDraft(Guid? TicketTypeId, Guid? EventSlotId, string Description, decimal UnitPrice, int Quantity);

/// <summary>
/// A person attending (one per place; see <see cref="AttendeeCapture"/>), linked by LineIndex (into <see cref="BookingDraft.Lines"/>) to the line whose
/// place they hold. UserId is their account when known, e.g. the person booking.
/// </summary>
public sealed record AttendeeDraft(
    int LineIndex, string FullName, string Email, string? Phone = null, Guid? UserId = null, IReadOnlyList<AnswerDraft>? Answers = null);
