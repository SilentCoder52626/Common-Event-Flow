namespace EventFlow.Domain.Common.Errors;

/// <summary>
/// Stable, machine-readable error codes returned in the <c>code</c> field of API error responses
/// (PRD §16.1). Clients may branch on these values, so never rename an existing code.
/// </summary>
public static class ErrorCodes
{
    // General
    public const string BadRequest = "BAD_REQUEST";
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string Unauthenticated = "UNAUTHENTICATED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string Conflict = "CONFLICT";
    public const string RateLimited = "RATE_LIMITED";
    public const string PayloadTooLarge = "PAYLOAD_TOO_LARGE";
    public const string InternalError = "INTERNAL_ERROR";

    // Identity and accounts
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string AccountSuspended = "ACCOUNT_SUSPENDED";
    public const string AccountDeactivated = "ACCOUNT_DEACTIVATED";
    public const string EmailAlreadyRegistered = "EMAIL_ALREADY_REGISTERED";
    public const string EmailNotConfirmed = "EMAIL_NOT_CONFIRMED";
    public const string InvalidRefreshToken = "INVALID_REFRESH_TOKEN";

    /// <summary>The refresh token was rotated moments ago by a parallel request; retry, do not sign out.</summary>
    public const string RefreshTokenRotated = "REFRESH_TOKEN_ROTATED";
    public const string InvalidOrExpiredToken = "INVALID_OR_EXPIRED_TOKEN";

    // Organizers
    public const string OrganizerProfileExists = "ORGANIZER_PROFILE_EXISTS";
    public const string OrganizerProfileNotFound = "ORGANIZER_PROFILE_NOT_FOUND";

    // Catalog
    public const string CategoryNameTaken = "CATEGORY_NAME_TAKEN";
    public const string CategorySlugTaken = "CATEGORY_SLUG_TAKEN";
    public const string EventNotEditable = "EVENT_NOT_EDITABLE";
    public const string EventNotPublishable = "EVENT_NOT_PUBLISHABLE";
    public const string InvalidStatusTransition = "INVALID_STATUS_TRANSITION";
    public const string EventFieldLocked = "EVENT_FIELD_LOCKED";
    public const string EventNotFeaturable = "EVENT_NOT_FEATURABLE";
    public const string InvalidImage = "INVALID_IMAGE";
    public const string GalleryFull = "GALLERY_FULL";

    // Inventory
    public const string TicketsNotUsed = "TICKETS_NOT_USED";
    public const string TicketInUse = "TICKET_IN_USE";
    public const string SlotsNotUsed = "SLOTS_NOT_USED";
    public const string SlotInUse = "SLOT_IN_USE";
    public const string CapacityBelowBooked = "CAPACITY_BELOW_BOOKED";

    /// <summary>The record changed since the client read it; reload and reapply the edit.</summary>
    public const string StaleVersion = "STALE_VERSION";

    // Booking and inventory
    public const string EventNotBookable = "EVENT_NOT_BOOKABLE";
    public const string BookingWindowClosed = "BOOKING_WINDOW_CLOSED";
    public const string TicketSoldOut = "TICKET_SOLD_OUT";
    public const string SlotSoldOut = "SLOT_SOLD_OUT";
    public const string EventCapacityExceeded = "EVENT_CAPACITY_EXCEEDED";
    public const string BookingLimitExceeded = "BOOKING_LIMIT_EXCEEDED";
    public const string ReservationExpired = "RESERVATION_EXPIRED";
    public const string DuplicateRequest = "DUPLICATE_REQUEST";
    public const string BookingNotCancellable = "BOOKING_NOT_CANCELLABLE";
    public const string NotOnSale = "NOT_ON_SALE";

    // Payments
    public const string PaymentVerificationFailed = "PAYMENT_VERIFICATION_FAILED";
    public const string PaymentProviderUnavailable = "PAYMENT_PROVIDER_UNAVAILABLE";
    public const string PaymentNotAllowed = "PAYMENT_NOT_ALLOWED";
    public const string RefundNotAllowed = "REFUND_NOT_ALLOWED";

    // Check-in
    public const string TicketAlreadyCheckedIn = "TICKET_ALREADY_CHECKED_IN";

    // Authorization
    public const string ForbiddenEventAccess = "FORBIDDEN_EVENT_ACCESS";
}
