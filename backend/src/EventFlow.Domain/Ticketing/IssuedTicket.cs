using System.Security.Cryptography;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Ticketing;

public enum IssuedTicketStatus
{
    /// <summary>Admits its holder (subject to check-in rules, Phase 7.3).</summary>
    Valid,

    /// <summary>No longer admits anyone: the booking was cancelled (FR-CHK-08).</summary>
    Void,
}

/// <summary>
/// One attendee's admission to an event (FR-CHK-01..03, PRD §12.6), issued once per attendee when
/// their booking is confirmed. Two identifiers, kept apart (PRD §15): a short public code people can
/// read out or type ("TK-7K3M9-QX2AB"), and a secret token carried in the QR code. Only the token's
/// SHA-256 hash is stored; the token itself is derived from the ticket's id with a server key, so it
/// can be shown again but not recovered from the database. Bumping TokenVersion replaces the token
/// (for a leaked QR) without changing the ticket.
/// </summary>
public sealed class IssuedTicket : IConcurrencyStamped
{
    public const int CodeLength = 14; // "TK-" + 5 + "-" + 5
    public const int TokenHashLength = 32;
    public const int VoidReasonMaxLength = 500;
    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";

    private IssuedTicket()
    {
        // for EF Core
    }

    private IssuedTicket(Guid id, Booking booking, Attendee attendee, BookingItem item, byte[] tokenHash, DateTimeOffset now)
    {
        Id = id;
        BookingId = booking.Id;
        AttendeeId = attendee.Id;
        EventId = booking.EventId;
        BookingItemId = item.Id;
        TicketTypeId = item.TicketTypeId;
        EventSlotId = item.EventSlotId;
        TokenVersion = 1;
        TokenHash = tokenHash;
        Status = IssuedTicketStatus.Valid;
        IssuedAtUtc = now;
        RegenerateCode();
    }

    public Guid Id { get; private set; }

    public Guid BookingId { get; private set; }

    public Guid AttendeeId { get; private set; }

    public Guid EventId { get; private set; }

    public Guid BookingItemId { get; private set; }

    public Guid? TicketTypeId { get; private set; }

    public Guid? EventSlotId { get; private set; }

    /// <summary>Unique, unguessable enough to look up by hand, never sequential (PRD §12.6).</summary>
    public string PublicCode { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the QR token; unique.</summary>
    public byte[] TokenHash { get; private set; } = [];

    public int TokenVersion { get; private set; }

    public IssuedTicketStatus Status { get; private set; }

    public DateTimeOffset IssuedAtUtc { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public string? VoidReason { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// Tickets for a confirmed booking's attendees that do not have one yet (so issuing twice adds
    /// nothing). <paramref name="tokenHashFor"/> gives the hash of a ticket id's first token.
    /// </summary>
    public static IReadOnlyList<IssuedTicket> IssueFor(
        Booking booking,
        IEnumerable<Attendee> attendees,
        IEnumerable<BookingItem> items,
        IReadOnlySet<Guid> alreadyTicketed,
        Func<Guid, byte[]> tokenHashFor,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(attendees);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(alreadyTicketed);
        ArgumentNullException.ThrowIfNull(tokenHashFor);
        if (booking.Status != BookingStatus.Confirmed)
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "Tickets are issued for confirmed bookings only.", ErrorType.Conflict);
        }

        var lines = items.ToDictionary(i => i.Id);
        return attendees
            .Where(a => a.BookingId == booking.Id && !alreadyTicketed.Contains(a.Id))
            .OrderBy(a => a.Position)
            .Select(a =>
            {
                var item = lines.TryGetValue(a.BookingItemId, out var line)
                    ? line
                    : throw new InvalidOperationException($"Attendee {a.Id} holds a place on a line that is not in booking {booking.Id}.");
                var id = Guid.NewGuid();
                var hash = tokenHashFor(id);
                return hash.Length == TokenHashLength
                    ? new IssuedTicket(id, booking, a, item, hash, now)
                    : throw new ArgumentException("A token hash is 32 bytes (SHA-256).", nameof(tokenHashFor));
            })
            .ToList();
    }

    /// <summary>The booking was cancelled: the ticket admits no one any more. Repeating changes nothing.</summary>
    public bool Void(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status == IssuedTicketStatus.Void)
        {
            return false;
        }
        Status = IssuedTicketStatus.Void;
        VoidedAtUtc = now;
        var why = reason.Trim();
        VoidReason = why.Length <= VoidReasonMaxLength ? why : why[..VoidReasonMaxLength];
        return true;
    }

    /// <summary>A new random public code, e.g. after the unlikely clash with an existing one.</summary>
    public void RegenerateCode()
    {
        Span<char> code = stackalloc char[10];
        for (var i = 0; i < code.Length; i++)
        {
            code[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }
        PublicCode = $"TK-{code[..5]}-{code[5..]}";
    }

    /// <summary>Normalizes a code someone typed ("tk 7k3m9 qx2ab" → "TK-7K3M9-QX2AB"); null if it cannot be one.</summary>
    public static string? NormalizeCode(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }
        var chars = input.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray();
        var body = chars.Length == 12 && chars[0] == 'T' && chars[1] == 'K' ? chars[2..] : chars;
        return body.Length == 10 && body.All(c => CodeAlphabet.Contains(c, StringComparison.Ordinal))
            ? $"TK-{new string(body[..5])}-{new string(body[5..])}"
            : null;
    }
}
