using System.Security.Cryptography;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;

namespace EventFlow.Domain.Catalog;

/// <summary>
/// An event an organizer runs (PRD §5.1, §12.2). Created as a draft; details, inventory and
/// publishing are added in later phases. Times are stored in UTC with the event's time zone.
/// </summary>
public sealed class Event : AuditableEntity, IConcurrencyStamped
{
    public const int TitleMinLength = 3;
    public const int TitleMaxLength = 150;
    public const int SummaryMaxLength = 280;
    public const int DescriptionMaxLength = 10_000;
    public const int SlugMaxLength = 90;
    public const int SlugSuffixLength = 6;
    public const int MaxCapacity = 100_000;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(60);

    private Event()
    {
        // for EF Core
    }

    /// <summary>The owning organizer's user id (exactly one owner, PRD rule 2).</summary>
    public Guid OrganizerUserId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Unique and stable: set once from the title plus a random suffix.</summary>
    public string Slug { get; private set; } = string.Empty;

    /// <summary>One or two sentences for listings and link previews.</summary>
    public string? Summary { get; private set; }

    public string? Description { get; private set; }

    public EventFormat Format { get; private set; }

    public EventMode Mode { get; private set; }

    public EventStatus Status { get; private set; }

    /// <summary>IANA zone the organizer works in, e.g. "Asia/Kathmandu".</summary>
    public string TimeZoneId { get; private set; } = string.Empty;

    public DateTimeOffset StartsAtUtc { get; private set; }

    public DateTimeOffset EndsAtUtc { get; private set; }

    /// <summary>When booking opens; null means "as soon as the event is published".</summary>
    public DateTimeOffset? BookingOpensAtUtc { get; private set; }

    /// <summary>When booking closes; null means "when the event starts".</summary>
    public DateTimeOffset? BookingClosesAtUtc { get; private set; }

    /// <summary>Maximum attendees for the whole event; null means only ticket/slot limits apply.</summary>
    public int? Capacity { get; private set; }

    public BookingModel BookingModel { get; private set; }

    public SlotCapacityPolicy SlotCapacityPolicy { get; private set; }

    /// <summary>When the event was first published; kept through unpublish/republish.</summary>
    public DateTimeOffset? PublishedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    /// <summary>Shown to attendees in cancellation notices (FR-EVT-13).</summary>
    public string? CancellationReason { get; private set; }

    public const int CancellationReasonMinLength = 10;
    public const int CancellationReasonMaxLength = 500;

    /// <summary>An administrator's hold on the event (FR-ADM-03); see <see cref="EventModeration"/>.</summary>
    public EventModeration Moderation { get; private set; }

    /// <summary>Why it is hidden or suspended; shown to the organizer. Null when not moderated.</summary>
    public string? ModerationReason { get; private set; }

    public DateTimeOffset? ModeratedAtUtc { get; private set; }

    public const int ModerationReasonMaxLength = AdminReason.MaxLength;

    /// <summary>Whether visitors can see the event at all (a suspended one is gone from the public site).</summary>
    public bool IsSuspended => Moderation == EventModeration.Suspended;

    /// <summary>Physical/hybrid events: where it happens (public).</summary>
    public EventVenue? Venue { get; private set; }

    /// <summary>Online/hybrid events: how to join. The join link inside is private.</summary>
    public EventOnlineAccess? Online { get; private set; }

    /// <summary>What still blocks publishing (Phase 2.5 enforces this).</summary>
    public IReadOnlyList<string> MissingForPublish() => EventLocationRules.MissingForPublish(Mode, Venue, Online);

    /// <summary>Everything about the event itself that blocks publishing: location plus tickets and slots.</summary>
    public IReadOnlyList<string> MissingForPublish(IReadOnlyCollection<TicketType> tickets, IReadOnlyCollection<EventSlot> slots) =>
        [.. MissingForPublish(), .. InventoryPublishRules.Problems(this, tickets, slots)];

    /// <summary>Optimistic-concurrency token; renewed on every save (see <see cref="IConcurrencyStamped"/>).</summary>
    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// Places held by unpaid or in-progress bookings. Changed only by atomic SQL updates in the
    /// inventory reservation service (Phase 3.7), never by editing the event, so bookings do not
    /// change its version.
    /// </summary>
    public int ReservedQuantity { get; private set; }

    /// <summary>Places taken by confirmed bookings (see <see cref="ReservedQuantity"/>).</summary>
    public int ConfirmedQuantity { get; private set; }

    public InventoryCounts Counts => new(Capacity, ReservedQuantity, ConfirmedQuantity);

    /// <summary>Fields that cannot change once the event has been published (bookings depend on them).</summary>
    public static readonly IReadOnlyList<string> FieldsLockedAfterPublish = ["bookingModel", "slotCapacityPolicy", "timeZoneId"];

    /// <summary>True once the event has ever been public, so bookings may exist.</summary>
    public bool HasBeenPublished => PublishedAtUtc is not null;

    /// <summary>
    /// Creates a draft. Throws DomainException listing every invalid field. The category's existence
    /// and status are checked by the caller, which has database access.
    /// </summary>
    public static Event CreateDraft(Guid organizerUserId, EventDraftDetails details, DateTimeOffset now)
    {
        if (organizerUserId == Guid.Empty)
        {
            throw new ArgumentException("An event must have an owner.", nameof(organizerUserId));
        }

        var valid = Validate(details, now, requireFutureStart: true);
        return new Event
        {
            OrganizerUserId = organizerUserId,
            Status = EventStatus.Draft,
            Slug = MakeSlug(valid.Title),
            Title = valid.Title,
            Summary = valid.Summary,
            Description = valid.Description,
            CategoryId = valid.CategoryId,
            Format = valid.Format,
            Mode = valid.Mode,
            TimeZoneId = valid.TimeZoneId,
            StartsAtUtc = valid.StartsAtUtc,
            EndsAtUtc = valid.EndsAtUtc,
            BookingOpensAtUtc = valid.BookingOpensAtUtc,
            BookingClosesAtUtc = valid.BookingClosesAtUtc,
            Capacity = valid.Capacity,
            BookingModel = valid.BookingModel,
            SlotCapacityPolicy = valid.SlotCapacityPolicy,
            Venue = valid.Venue,
            Online = valid.Online,
        };
    }

    /// <summary>
    /// Replaces mode, venue and online access together, so they can never disagree. Not allowed
    /// once the event is cancelled or completed.
    /// </summary>
    public void SetLocation(EventMode? mode, VenueDetails? venue, OnlineAccessDetails? online)
    {
        if (EventStatusRules.IsFinal(Status))
        {
            throw new DomainException(ErrorCodes.EventNotEditable, $"A {Describe(Status)} event cannot be changed.", ErrorType.BusinessRule);
        }

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        if (mode is null || !Enum.IsDefined(mode.Value))
        {
            Fail("mode", "Choose physical, online or hybrid.");
        }
        var (validVenue, validOnline) = EventLocationRules.Validate(mode, venue, online, Fail);

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The location has invalid fields.", ErrorType.Validation, errors);
        }

        Mode = mode!.Value;
        Venue = validVenue;
        Online = validOnline;
    }

    /// <summary>
    /// Replaces the event's details (FR-EVT-12); location has its own method. Once published,
    /// <see cref="FieldsLockedAfterPublish"/> cannot change, and a changed start must still be in
    /// the future. Returns true when the schedule changed on a published event, which attendees
    /// must be told about (FR-EVT-14).
    /// </summary>
    public bool UpdateDetails(EventDraftDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (EventStatusRules.IsFinal(Status))
        {
            throw new DomainException(ErrorCodes.EventNotEditable, $"A {Describe(Status)} event cannot be changed.", ErrorType.BusinessRule);
        }

        // Location is not part of this update: validate against the current mode, without venue/online.
        var input = details with { Mode = Mode, Venue = null, Online = null };
        var zone = EventTime.FindZone(input.TimeZoneId);
        var startChanged = zone is null || input.StartsAtLocal is null
            || EventTime.ToUtc(input.StartsAtLocal.Value, zone).Utc != StartsAtUtc;
        var valid = Validate(input, now, requireFutureStart: startChanged);

        if (HasBeenPublished)
        {
            var locked = new Dictionary<string, string[]>();
            if (valid.BookingModel != BookingModel)
            {
                locked["bookingModel"] = ["The booking model cannot change after the event has been published."];
            }
            if (valid.SlotCapacityPolicy != SlotCapacityPolicy)
            {
                locked["slotCapacityPolicy"] = ["The slot capacity rule cannot change after the event has been published."];
            }
            if (valid.TimeZoneId != TimeZoneId)
            {
                locked["timeZoneId"] = ["The time zone cannot change after the event has been published."];
            }
            if (locked.Count > 0)
            {
                throw new DomainException(
                    ErrorCodes.EventFieldLocked, "Some fields can no longer change because the event has been published.",
                    ErrorType.BusinessRule, locked);
            }
        }

        InventoryCapacity.EnsureCoversHeld(valid.Capacity, Counts, "capacity", "the event");

        var scheduleChanged = HasBeenPublished && (valid.StartsAtUtc != StartsAtUtc || valid.EndsAtUtc != EndsAtUtc);

        Title = valid.Title;
        Summary = valid.Summary;
        Description = valid.Description;
        CategoryId = valid.CategoryId;
        Format = valid.Format;
        TimeZoneId = valid.TimeZoneId;
        StartsAtUtc = valid.StartsAtUtc;
        EndsAtUtc = valid.EndsAtUtc;
        BookingOpensAtUtc = valid.BookingOpensAtUtc;
        BookingClosesAtUtc = valid.BookingClosesAtUtc;
        Capacity = valid.Capacity;
        BookingModel = valid.BookingModel;
        SlotCapacityPolicy = valid.SlotCapacityPolicy;
        return scheduleChanged;
    }

    /// <summary>
    /// Everything that currently prevents publishing (FR-EVT-11). The caller supplies facts that
    /// need the database: the organizer's profile, the category, and the event's tickets and slots.
    /// </summary>
    public IReadOnlyList<string> PublishBlockers(DateTimeOffset now, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var blockers = new List<string>(MissingForPublish(context.Tickets, context.Slots));
        if (!context.OrganizerHasProfile)
        {
            blockers.Add("Create your organizer profile first; it is shown on the public event page.");
        }
        if (IsSuspended)
        {
            blockers.Add($"An administrator suspended this event: {ModerationReason}");
        }
        if (!context.CategoryIsActive)
        {
            blockers.Add("The category is no longer available. Choose another category.");
        }
        if (StartsAtUtc <= now)
        {
            blockers.Add("The event has already started. Change the date first.");
        }
        else if (BookingClosesAtUtc is { } closes && closes <= now)
        {
            blockers.Add("The booking window has already closed. Change it first.");
        }
        return blockers;
    }

    /// <summary>Publishes (or re-publishes) the event, if nothing blocks it.</summary>
    public void Publish(DateTimeOffset now, PublishContext context)
    {
        EnsureCanMove(EventStatus.Published);

        var blockers = PublishBlockers(now, context);
        if (blockers.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.EventNotPublishable,
                "The event cannot be published yet.",
                ErrorType.BusinessRule,
                new Dictionary<string, string[]> { ["publish"] = [.. blockers] });
        }

        Status = EventStatus.Published;
        PublishedAtUtc ??= now;
    }

    /// <summary>Hides a published event from the public; existing bookings stay valid.</summary>
    public void Unpublish()
    {
        EnsureCanMove(EventStatus.Unpublished);
        Status = EventStatus.Unpublished;
    }

    /// <summary>Cancels the event for good (FR-EVT-13). The reason is shown to attendees.</summary>
    public void Cancel(string? reason, DateTimeOffset now)
    {
        EnsureCanMove(EventStatus.Cancelled);

        var clean = reason?.Trim();
        if (clean is null || clean.Length is < CancellationReasonMinLength or > CancellationReasonMaxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Explain why the event is cancelled.",
                ErrorType.Validation,
                new Dictionary<string, string[]>
                {
                    ["reason"] = [$"Give a reason of {CancellationReasonMinLength}-{CancellationReasonMaxLength} characters; attendees will see it."],
                });
        }

        Status = EventStatus.Cancelled;
        CancelledAtUtc = now;
        CancellationReason = clean;
    }

    /// <summary>
    /// Hides, suspends or restores the event (FR-ADM-03). The reason is required every time: it is
    /// audited, and for a hold it is shown to the organizer.
    /// </summary>
    public void Moderate(EventModeration state, string? reason, DateTimeOffset now)
    {
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown moderation state.");
        }
        var clean = AdminReason.Require(reason);
        if (state == Moderation)
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition,
                state == EventModeration.None ? "The event is not hidden or suspended." : $"The event is already {state.ToString().ToLowerInvariant()}.",
                ErrorType.Conflict);
        }
        if (state != EventModeration.None && !HasBeenPublished)
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition,
                "This event has never been public, so there is nothing to hide or suspend.",
                ErrorType.Conflict);
        }

        Moderation = state;
        ModerationReason = state == EventModeration.None ? null : clean;
        ModeratedAtUtc = now;
    }

    /// <summary>Marks a finished event as completed. Only possible once it has ended.</summary>
    public void Complete(DateTimeOffset now)
    {
        EnsureCanMove(EventStatus.Completed);
        if (now < EndsAtUtc)
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition,
                "An event can only be completed after it has ended.",
                ErrorType.BusinessRule);
        }
        Status = EventStatus.Completed;
    }

    private void EnsureCanMove(EventStatus target)
    {
        if (!EventStatusRules.CanMove(Status, target))
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition,
                $"A {Describe(Status)} event cannot be {Verb(target)}.",
                ErrorType.Conflict);
        }
    }

    private static string Describe(EventStatus status) => status.ToString().ToLowerInvariant();

    private static string Verb(EventStatus target) => target switch
    {
        EventStatus.Published => "published",
        EventStatus.Unpublished => "unpublished",
        EventStatus.Cancelled => "cancelled",
        EventStatus.Completed => "marked completed",
        _ => "moved to " + Describe(target),
    };

    /// <summary>Gives the event a fresh random slug suffix (used only if a slug collision occurs on insert).</summary>
    public void RegenerateSlug() => Slug = MakeSlug(Title);

    private static ValidEventDetails Validate(EventDraftDetails d, DateTimeOffset now, bool requireFutureStart)
    {
        ArgumentNullException.ThrowIfNull(d);
        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        var title = d.Title?.Trim() ?? string.Empty;
        if (title.Length is < TitleMinLength or > TitleMaxLength)
        {
            Fail("title", $"Title must be {TitleMinLength}-{TitleMaxLength} characters.");
        }

        var summary = Clean(d.Summary);
        if (summary?.Length > SummaryMaxLength)
        {
            Fail("summary", $"Summary must be at most {SummaryMaxLength} characters.");
        }

        var description = Clean(d.Description);
        if (description?.Length > DescriptionMaxLength)
        {
            Fail("description", $"Description must be at most {DescriptionMaxLength} characters.");
        }

        if (d.CategoryId is null || d.CategoryId == Guid.Empty)
        {
            Fail("categoryId", "Choose a category.");
        }

        CheckEnum(d.Format, "format", "Choose the event format.");
        CheckEnum(d.Mode, "mode", "Choose physical, online or hybrid.");
        CheckEnum(d.BookingModel, "bookingModel", "Choose how attendees book: tickets, slots or both.");
        CheckEnum<SlotCapacityPolicy>(d.SlotCapacityPolicy ?? SlotCapacityPolicy.SharedEventCapacity, "slotCapacityPolicy", "Unknown slot capacity policy.");

        var (venue, online) = EventLocationRules.Validate(d.Mode, d.Venue, d.Online, Fail);

        if (d.Capacity is < 1 or > MaxCapacity)
        {
            Fail("capacity", $"Capacity must be between 1 and {MaxCapacity}, or empty for no overall limit.");
        }

        // ---- Times ------------------------------------------------------------------------
        var zone = EventTime.FindZone(d.TimeZoneId);
        if (zone is null)
        {
            Fail("timeZoneId", "Choose a valid time zone, e.g. Asia/Kathmandu.");
        }

        DateTimeOffset? Convert(DateTime? local, string field, bool required)
        {
            if (local is null)
            {
                if (required)
                {
                    Fail(field, "This date and time is required.");
                }
                return null;
            }
            if (zone is null)
            {
                return null;
            }
            var (utc, error) = EventTime.ToUtc(local.Value, zone);
            if (error is not null)
            {
                Fail(field, error);
            }
            return utc;
        }

        var starts = Convert(d.StartsAtLocal, "startsAtLocal", required: true);
        var ends = Convert(d.EndsAtLocal, "endsAtLocal", required: true);
        var opens = Convert(d.BookingOpensAtLocal, "bookingOpensAtLocal", required: false);
        var closes = Convert(d.BookingClosesAtLocal, "bookingClosesAtLocal", required: false);

        if (starts is { } s)
        {
            if (requireFutureStart && s <= now)
            {
                Fail("startsAtLocal", "The event must start in the future.");
            }

            if (ends is { } e)
            {
                if (e <= s)
                {
                    Fail("endsAtLocal", "The event must end after it starts.");
                }
                else if (e - s > MaxDuration)
                {
                    Fail("endsAtLocal", $"An event can last at most {MaxDuration.TotalDays:0} days.");
                }
            }

            if (closes is { } c && c > (ends ?? s))
            {
                Fail("bookingClosesAtLocal", "Booking must close before the event ends.");
            }
        }

        if (opens is { } o && closes is { } cl && o >= cl)
        {
            Fail("bookingOpensAtLocal", "Booking must open before it closes.");
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The event has invalid fields.", ErrorType.Validation, errors);
        }

        return new ValidEventDetails(
            title, summary, description, d.CategoryId!.Value, d.Format!.Value, d.Mode!.Value, zone!.Id,
            starts!.Value, ends!.Value, opens, closes, d.Capacity, d.BookingModel!.Value,
            d.SlotCapacityPolicy ?? SlotCapacityPolicy.SharedEventCapacity, venue, online);

        void CheckEnum<T>(T? value, string field, string message)
            where T : struct, Enum
        {
            if (value is null || !Enum.IsDefined(value.Value))
            {
                Fail(field, message);
            }
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Title slug plus a random suffix, so events with the same title never collide and the URL
    /// never needs to change when the title is edited. Non-Latin titles fall back to "event".
    /// </summary>
    private static string MakeSlug(string title)
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789"; // no look-alikes (0/o, 1/l/i)
        var suffix = new string(Enumerable.Range(0, SlugSuffixLength)
            .Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)])
            .ToArray());

        var basePart = Common.Slug.From(title, SlugMaxLength - SlugSuffixLength - 1);
        return $"{(basePart.Length == 0 ? "event" : basePart)}-{suffix}";
    }

    private sealed record ValidEventDetails(
        string Title, string? Summary, string? Description, Guid CategoryId, EventFormat Format, EventMode Mode,
        string TimeZoneId, DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc, DateTimeOffset? BookingOpensAtUtc,
        DateTimeOffset? BookingClosesAtUtc, int? Capacity, BookingModel BookingModel, SlotCapacityPolicy SlotCapacityPolicy,
        EventVenue? Venue, EventOnlineAccess? Online);
}

/// <summary>
/// Draft fields as entered by the organizer. Dates are local wall-clock times in
/// <see cref="TimeZoneId"/> (no offset); the domain converts them to UTC.
/// </summary>
public sealed record EventDraftDetails(
    string? Title,
    string? Summary,
    string? Description,
    Guid? CategoryId,
    EventFormat? Format,
    EventMode? Mode,
    string? TimeZoneId,
    DateTime? StartsAtLocal,
    DateTime? EndsAtLocal,
    DateTime? BookingOpensAtLocal,
    DateTime? BookingClosesAtLocal,
    int? Capacity,
    BookingModel? BookingModel,
    SlotCapacityPolicy? SlotCapacityPolicy,
    VenueDetails? Venue = null,
    OnlineAccessDetails? Online = null);

/// <summary>
/// Facts the publish rules need from outside the event. Tickets and slots are required so no
/// caller can publish without the inventory checks (PRD §5.5).
/// </summary>
public sealed record PublishContext(
    bool OrganizerHasProfile,
    bool CategoryIsActive,
    IReadOnlyCollection<TicketType> Tickets,
    IReadOnlyCollection<EventSlot> Slots);
