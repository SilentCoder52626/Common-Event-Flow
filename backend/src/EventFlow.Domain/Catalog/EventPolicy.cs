using System.Globalization;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Catalog;

/// <summary>
/// One version of an event's cancellation and refund policy (PRD §7.5, FR-EVT-19). Versions are
/// never edited: a change creates the next version, and each booking keeps the version it was
/// made under, so later changes cannot rewrite what an attendee agreed to.
/// </summary>
public sealed class EventPolicy : AuditableEntity
{
    public const int MaxDeadlineHours = 24 * 365;
    public const int TermsMaxLength = 5000;
    public const int DefaultDeadlineHours = 24;

    private EventPolicy()
    {
        // for EF Core
    }

    public Guid EventId { get; private set; }

    /// <summary>1 for the first policy, then +1 per change.</summary>
    public int Version { get; private set; }

    public bool AttendeeCancellationAllowed { get; private set; }

    /// <summary>
    /// Attendees may cancel until this many hours before the event starts. Relative to the start,
    /// so the deadline moves with the event if its date changes. Null when cancellation is off.
    /// </summary>
    public int? CancellationDeadlineHours { get; private set; }

    /// <summary>
    /// Share of the paid amount refunded when an attendee cancels in time: 100 = full refund,
    /// 80 = a 20% cancellation fee, 0 = no refund.
    /// </summary>
    public int RefundPercent { get; private set; }

    /// <summary>Whether the organizer may cancel individual bookings (FR-BKG-17).</summary>
    public bool OrganizerMayCancelBookings { get; private set; }

    /// <summary>Whether a cancelled booking's places go back on sale.</summary>
    public bool ReleaseInventoryOnCancellation { get; private set; }

    public string? Terms { get; private set; }

    /// <summary>
    /// The policy every new event starts with: attendees may cancel until 24 h before the start,
    /// without a refund. Deliberately cautious (product decision on PRD open decision 8): an
    /// organizer who never reviews the policy does not owe refunds; they opt in to refunds.
    /// </summary>
    public static EventPolicy CreateDefault(Guid eventId) => new()
    {
        EventId = eventId,
        Version = 1,
        AttendeeCancellationAllowed = true,
        CancellationDeadlineHours = DefaultDeadlineHours,
        RefundPercent = 0,
        OrganizerMayCancelBookings = true,
        ReleaseInventoryOnCancellation = true,
    };

    /// <summary>Creates the next version from the given settings. Throws DomainException on invalid input.</summary>
    public EventPolicy Next(PolicyDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var errors = new Dictionary<string, string[]>();

        if (details.AttendeeCancellationAllowed)
        {
            if (details.CancellationDeadlineHours is null or < 0 or > MaxDeadlineHours)
            {
                errors["cancellationDeadlineHours"] = [$"Give the deadline in hours before the start (0-{MaxDeadlineHours})."];
            }
            if (details.RefundPercent is < 0 or > 100)
            {
                errors["refundPercent"] = ["The refund must be between 0 and 100 percent."];
            }
        }

        var terms = string.IsNullOrWhiteSpace(details.Terms) ? null : details.Terms.Trim();
        if (terms?.Length > TermsMaxLength)
        {
            errors["terms"] = [$"Terms must be at most {TermsMaxLength} characters."];
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The policy has invalid fields.", ErrorType.Validation, errors);
        }

        return new EventPolicy
        {
            EventId = EventId,
            Version = Version + 1,
            AttendeeCancellationAllowed = details.AttendeeCancellationAllowed,
            // Values that do not apply are normalized away, so a policy never says two things.
            CancellationDeadlineHours = details.AttendeeCancellationAllowed ? details.CancellationDeadlineHours : null,
            RefundPercent = details.AttendeeCancellationAllowed ? details.RefundPercent : 0,
            OrganizerMayCancelBookings = details.OrganizerMayCancelBookings,
            ReleaseInventoryOnCancellation = details.ReleaseInventoryOnCancellation,
            Terms = terms,
        };
    }

    /// <summary>Whether an attendee may still cancel at <paramref name="now"/> for an event starting at <paramref name="startsAtUtc"/>.</summary>
    public bool CanAttendeeCancel(DateTimeOffset now, DateTimeOffset startsAtUtc) =>
        AttendeeMayCancel(AttendeeCancellationAllowed, CancellationDeadlineHours, now, startsAtUtc);

    /// <summary>The attendee-cancellation rule, shared with the snapshot each booking keeps.</summary>
    public static bool AttendeeMayCancel(bool allowed, int? deadlineHours, DateTimeOffset now, DateTimeOffset startsAtUtc) =>
        allowed && deadlineHours is { } hours && now <= startsAtUtc.AddHours(-hours);

    /// <summary>Plain-language summary shown before booking and in confirmations.</summary>
    public string Describe() => Describe(AttendeeCancellationAllowed, CancellationDeadlineHours, RefundPercent);

    /// <summary>The wording, shared with the snapshot each booking keeps.</summary>
    public static string Describe(bool attendeeCancellationAllowed, int? cancellationDeadlineHours, int refundPercent)
    {
        if (!attendeeCancellationAllowed)
        {
            return "Bookings cannot be cancelled by attendees.";
        }

        var deadline = cancellationDeadlineHours switch
        {
            0 => "until the event starts",
            1 => "until 1 hour before the event starts",
            { } h when h % 24 == 0 && h >= 48 => $"until {(h / 24).ToString(CultureInfo.InvariantCulture)} days before the event starts",
            { } h => $"until {h.ToString(CultureInfo.InvariantCulture)} hours before the event starts",
            _ => "until the event starts",
        };

        return refundPercent switch
        {
            100 => $"Free cancellation {deadline} (full refund).",
            0 => $"Cancellation allowed {deadline}, without a refund.",
            var p => $"Cancellation allowed {deadline}, with a {p.ToString(CultureInfo.InvariantCulture)}% refund.",
        };
    }
}

/// <summary>Policy settings as entered by the organizer.</summary>
public sealed record PolicyDetails(
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    bool OrganizerMayCancelBookings,
    bool ReleaseInventoryOnCancellation,
    string? Terms);
