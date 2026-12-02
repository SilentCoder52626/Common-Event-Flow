using System.Security.Cryptography;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Bookings;

/// <summary>A status change and the inventory work it needs (see <see cref="BookingStatusRules.EffectOf"/>).</summary>
public sealed record BookingTransition(BookingStatus? From, BookingStatus To, InventoryEffect Effect);

/// <summary>
/// A user's booking for one event (PRD §12.4): priced lines, the people attending, the policy it
/// was made under and its status history. Every status change goes through this class, which
/// enforces <see cref="BookingStatusRules"/> and records who made it and why.
/// </summary>
public sealed class Booking : AuditableEntity, IConcurrencyStamped
{
    public const int MaxLines = 20;
    public const int MaxPlaces = 100;
    public const int IdempotencyKeyMinLength = 8;
    public const int IdempotencyKeyMaxLength = 100;
    public const int NumberLength = 12; // "EF-7K3M-9QX2"
    public static readonly TimeSpan MaxReservationHold = TimeSpan.FromHours(2);

    /// <summary>No 0/O, 1/I/L or U: easy to read aloud and type from a screen or a phone call.</summary>
    private const string NumberAlphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly List<BookingItem> _items = [];
    private readonly List<Attendee> _attendees = [];
    private readonly List<BookingStatusChange> _history = [];

    private Booking()
    {
        // for EF Core
    }

    /// <summary>Unique, unguessable reference shown to people, e.g. "EF-7K3M-9QX2".</summary>
    public string PublicBookingNumber { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    public Guid EventId { get; private set; }

    public BookingStatus Status { get; private set; }

    /// <summary>What the booking currently takes from inventory.</summary>
    public InventoryHold Hold { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal FeeAmount { get; private set; }

    public decimal TaxAmount { get; private set; }

    /// <summary>Subtotal − discount + fee + tax. Zero for a free booking.</summary>
    public decimal TotalAmount { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    /// <summary>The client's key for this request: a retried submission finds this booking instead of making another (FR-BKG-13).</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    /// <summary>When the booked service starts; cancellation deadlines count back from it.</summary>
    public DateTimeOffset StartsAtUtc { get; private set; }

    /// <summary>Until when unpaid places are held. Null for free bookings.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    public DateTimeOffset? ConfirmedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancellationReason { get; private set; }

    public BookingActor? CancelledBy { get; private set; }

    public BookingPolicy Policy { get; private set; } = null!;

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public IReadOnlyList<BookingItem> Items => _items;

    public IReadOnlyList<Attendee> Attendees => _attendees;

    public IReadOnlyList<BookingStatusChange> History => _history;

    public bool PaymentRequired => TotalAmount > 0m;

    public int Places => _items.Sum(i => i.Quantity);

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// A new booking: free ones are confirmed at once, paid ones wait for payment until
    /// <paramref name="now"/> + <paramref name="reservationHold"/>. Returns the inventory work to do
    /// with it. Throws VALIDATION_FAILED listing every problem.
    /// </summary>
    public static (Booking Booking, InventoryEffect Effect) Create(BookingDraft draft, DateTimeOffset now, TimeSpan reservationHold)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.UserId == Guid.Empty || draft.EventId == Guid.Empty)
        {
            throw new ArgumentException("A booking needs a user and an event.", nameof(draft));
        }
        ArgumentNullException.ThrowIfNull(draft.Policy);
        Validate(draft);

        var booking = new Booking
        {
            UserId = draft.UserId,
            EventId = draft.EventId,
            CurrencyCode = draft.CurrencyCode,
            IdempotencyKey = draft.IdempotencyKey.Trim(),
            StartsAtUtc = draft.StartsAtUtc,
            Policy = draft.Policy,
            DiscountAmount = draft.DiscountAmount,
            FeeAmount = draft.FeeAmount,
            TaxAmount = draft.TaxAmount,
            CreatedAtUtc = now,
        };
        booking.RegenerateNumber();
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            booking._items.Add(new BookingItem(booking.Id, draft.Lines[i], draft.CurrencyCode, i));
        }
        for (var i = 0; i < draft.Attendees.Count; i++)
        {
            var attendee = draft.Attendees[i];
            booking._attendees.Add(new Attendee(booking.Id, booking._items[attendee.LineIndex].Id, attendee, i, now));
        }
        booking.Subtotal = booking._items.Sum(i => i.LineTotal);
        booking.TotalAmount = booking.Subtotal - booking.DiscountAmount + booking.FeeAmount + booking.TaxAmount;
        if (booking.TotalAmount < 0m)
        {
            throw Invalid("discountAmount", "The discount cannot exceed the amount payable.");
        }

        InventoryEffect effect;
        if (booking.PaymentRequired)
        {
            if (reservationHold <= TimeSpan.Zero || reservationHold > MaxReservationHold)
            {
                throw new ArgumentOutOfRangeException(nameof(reservationHold), reservationHold, "Hold places for up to two hours.");
            }
            booking.Status = BookingStatus.PendingPayment;
            booking.ExpiresAtUtc = now + reservationHold;
            effect = InventoryEffect.Reserve;
        }
        else
        {
            // FR-BKG-07: free bookings need no payment provider.
            booking.Status = BookingStatus.Confirmed;
            booking.ConfirmedAtUtc = now;
            effect = InventoryEffect.ReserveAndConfirm;
        }
        booking.Hold = BookingStatusRules.HoldAfter(InventoryHold.None, effect);
        booking._history.Add(new BookingStatusChange(booking.Id, null, booking.Status, BookingActor.Attendee, draft.UserId, null, now));
        return (booking, effect);
    }

    /// <summary>A new random number, e.g. after the unlikely clash with an existing one.</summary>
    /// <summary>A booking number as someone typed it ("ef 7k3m 9qx2") in its stored form ("EF-7K3M-9QX2"); null if it cannot be one.</summary>
    public static string? NormalizeNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var chars = text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray();
        return chars.Length == 10 && chars[0] == 'E' && chars[1] == 'F'
            ? $"EF-{new string(chars[2..6])}-{new string(chars[6..])}"
            : null;
    }

    public void RegenerateNumber()
    {
        Span<char> code = stackalloc char[8];
        for (var i = 0; i < code.Length; i++)
        {
            code[i] = NumberAlphabet[RandomNumberGenerator.GetInt32(NumberAlphabet.Length)];
        }
        PublicBookingNumber = $"EF-{code[..4]}-{code[4..]}";
    }

    /// <summary>
    /// Payment verified (or a review resolved in the attendee's favour). From PendingPayment the held
    /// places are confirmed; from Expired or a review after expiry, places must be taken again
    /// (<see cref="InventoryEffect.ReserveAndConfirm"/>), which fails if they were sold meanwhile.
    /// </summary>
    public BookingTransition Confirm(DateTimeOffset now, BookingActor actor, Guid? actorUserId = null, string? reason = null)
    {
        var transition = Move(BookingStatus.Confirmed, actor, actorUserId, Clean(reason), now);
        ConfirmedAtUtc = now;
        return transition;
    }

    /// <summary>The hold ran out without payment: the places go back on sale. Only once the hold has ended.</summary>
    public BookingTransition Expire(DateTimeOffset now)
    {
        if (Status == BookingStatus.PendingPayment && now < ExpiresAtUtc)
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition, "The reservation has not expired yet.", ErrorType.Conflict);
        }
        return Move(BookingStatus.Expired, BookingActor.System, null, "Not paid in time.", now);
    }

    /// <summary>Hands a payment problem (amount mismatch, late payment) to reconciliation. A reason is required.</summary>
    public BookingTransition MarkForPaymentReview(DateTimeOffset now, string reason, BookingActor actor = BookingActor.System, Guid? actorUserId = null) =>
        Move(BookingStatus.PaymentReview, actor, actorUserId, Required(reason), now);

    /// <summary>
    /// Cancels the booking. Before it is confirmed anyone involved may cancel. A confirmed booking
    /// may be cancelled by the attendee only within the policy's deadline, by the organizer only
    /// if the policy allows it, and by an administrator or the system always; everyone except the
    /// attendee must give a reason. Confirmed places go back on sale if the policy says so.
    /// </summary>
    public BookingTransition Cancel(DateTimeOffset now, BookingActor actor, Guid? actorUserId = null, string? reason = null)
    {
        var why = actor == BookingActor.Attendee ? Clean(reason) : Required(reason);
        if (Status == BookingStatus.Confirmed)
        {
            if (actor == BookingActor.Attendee && !Policy.AttendeeMayCancel(now, StartsAtUtc))
            {
                throw new DomainException(
                    ErrorCodes.BookingNotCancellable,
                    Policy.AttendeeCancellationAllowed
                        ? "The cancellation deadline for this booking has passed."
                        : "This event does not allow attendees to cancel.",
                    ErrorType.BusinessRule);
            }
            if (actor == BookingActor.Organizer && !Policy.OrganizerMayCancelBookings)
            {
                throw new DomainException(
                    ErrorCodes.BookingNotCancellable,
                    "This event's policy does not allow the organizer to cancel bookings.",
                    ErrorType.BusinessRule);
            }
        }

        var transition = Move(BookingStatus.Cancelled, actor, actorUserId, why, now);
        CancelledAtUtc = now;
        CancelledBy = actor;
        CancellationReason = why;
        return transition;
    }

    private BookingTransition Move(BookingStatus to, BookingActor actor, Guid? actorUserId, string? reason, DateTimeOffset now)
    {
        if (!BookingStatusRules.CanMove(Status, to))
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition,
                $"A {Describe(Status)} booking cannot become {Describe(to)}.",
                ErrorType.Conflict);
        }

        var from = Status;
        var effect = BookingStatusRules.EffectOf(Hold, to, Policy.ReleaseInventoryOnCancellation);
        Status = to;
        Hold = BookingStatusRules.HoldAfter(Hold, effect);
        _history.Add(new BookingStatusChange(Id, from, to, actor, actorUserId, reason, now));
        return new BookingTransition(from, to, effect);
    }

    private static void Validate(BookingDraft d)
    {
        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        if (!Currencies.IsKnown(d.CurrencyCode))
        {
            Fail("currencyCode", "Unknown currency.");
        }
        var key = d.IdempotencyKey?.Trim() ?? string.Empty;
        if (key.Length is < IdempotencyKeyMinLength or > IdempotencyKeyMaxLength
            || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':' or '.'))
        {
            Fail("idempotencyKey", $"Use {IdempotencyKeyMinLength}-{IdempotencyKeyMaxLength} letters, digits, '-', '_', ':' or '.'.");
        }

        var lines = d.Lines ?? [];
        if (lines.Count == 0)
        {
            Fail("lines", "Choose at least one ticket or time slot.");
        }
        else if (lines.Count > MaxLines)
        {
            Fail("lines", $"A booking can have at most {MaxLines} lines.");
        }
        var seen = new HashSet<(Guid?, Guid?)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.TicketTypeId is null && line.EventSlotId is null)
            {
                Fail($"lines[{i}]", "Each line needs a ticket type, a time slot or both.");
            }
            else if (!seen.Add((line.TicketTypeId, line.EventSlotId)))
            {
                Fail($"lines[{i}]", "The same ticket and slot appear twice; combine them into one line.");
            }
            if (line.Quantity < 1)
            {
                Fail($"lines[{i}].quantity", "Book at least one place.");
            }
            if (line.UnitPrice < 0m || (Currencies.IsKnown(d.CurrencyCode) && !Currencies.FitsMinorUnits(line.UnitPrice, d.CurrencyCode)))
            {
                Fail($"lines[{i}].unitPrice", "Not a valid price in this currency.");
            }
            if (string.IsNullOrWhiteSpace(line.Description) || line.Description.Trim().Length > BookingItem.DescriptionMaxLength)
            {
                Fail($"lines[{i}].description", $"Describe the line in 1-{BookingItem.DescriptionMaxLength} characters.");
            }
        }
        var places = lines.Sum(l => Math.Max(0, l.Quantity));
        if (places > MaxPlaces)
        {
            Fail("lines", $"A booking can hold at most {MaxPlaces} places.");
        }

        foreach (var (field, amount) in new[] { ("discountAmount", d.DiscountAmount), ("feeAmount", d.FeeAmount), ("taxAmount", d.TaxAmount) })
        {
            if (amount < 0m || (Currencies.IsKnown(d.CurrencyCode) && !Currencies.FitsMinorUnits(amount, d.CurrencyCode)))
            {
                Fail(field, "Not a valid amount in this currency.");
            }
        }

        var attendees = d.Attendees ?? [];
        if (attendees.Count == 0)
        {
            Fail("attendees", "Name at least one attendee.");
        }
        for (var i = 0; i < attendees.Count; i++)
        {
            var a = attendees[i];
            if (a.LineIndex < 0 || a.LineIndex >= lines.Count)
            {
                Fail($"attendees[{i}].lineIndex", "Refers to a line that does not exist.");
            }
            var name = a.FullName?.Trim() ?? string.Empty;
            if (name.Length is < Attendee.NameMinLength or > Attendee.NameMaxLength)
            {
                Fail($"attendees[{i}].fullName", $"Enter a name of {Attendee.NameMinLength}-{Attendee.NameMaxLength} characters.");
            }
            if (!ContactRules.IsEmail(a.Email?.Trim() ?? string.Empty))
            {
                Fail($"attendees[{i}].email", "Enter a valid email address.");
            }
            if ((a.Answers ?? []).Any(x => x.Value.Length > AttendeeAnswer.ValueMaxLength || x.QuestionLabel.Length > Catalog.AttendeeQuestion.LabelMaxLength))
            {
                Fail($"attendees[{i}].answers", "An answer is too long.");
            }
            if (!string.IsNullOrWhiteSpace(a.Phone) && !ContactRules.IsPhone(a.Phone.Trim()))
            {
                Fail($"attendees[{i}].phone", "Enter a phone number with digits, optionally starting with + and a country code.");
            }
        }
        // Each place has exactly one attendee, so each can receive their own ticket (PRD §12.4).
        for (var i = 0; i < lines.Count; i++)
        {
            var count = attendees.Count(a => a.LineIndex == i);
            if (lines[i].Quantity >= 1 && count != lines[i].Quantity)
            {
                Fail($"lines[{i}]", $"Give one attendee per place: {lines[i].Quantity} needed, {count} given.");
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The booking has invalid details.", ErrorType.Validation, errors);
        }
    }

    private static DomainException Invalid(string field, string message) => new(
        ErrorCodes.ValidationFailed, "The booking has invalid details.", ErrorType.Validation,
        new Dictionary<string, string[]> { [field] = [message] });

    private static string? Clean(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }
        var trimmed = reason.Trim();
        return trimmed.Length <= BookingStatusChange.ReasonMaxLength
            ? trimmed
            : throw Invalid("reason", $"At most {BookingStatusChange.ReasonMaxLength} characters.");
    }

    private static string Required(string? reason) => Clean(reason) ?? throw Invalid("reason", "Give a reason.");

    private static string Describe(BookingStatus status) => status switch
    {
        BookingStatus.PendingPayment => "pending payment",
        BookingStatus.PaymentReview => "payment review",
        _ => status.ToString().ToLowerInvariant(),
    };
}
