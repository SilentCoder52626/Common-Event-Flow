namespace EventFlow.Application.Bookings;

/// <summary>Booking settings ("Bookings" section).</summary>
public sealed class BookingOptions
{
    public const string SectionName = "Bookings";
    public const int MaxReservationMinutes = 120;
    public const int MaxPlacesPerUserLimit = 1000;

    /// <summary>How long unpaid places are held (PRD §7.4, open decision 2). Default 15 minutes.</summary>
    public int ReservationMinutes { get; set; } = 15;

    /// <summary>
    /// Platform cap on one person's places at one event, across all their active bookings (FR-BKG-14).
    /// Ticket and slot limits usually bind first; this is a safety net. Default 100.
    /// </summary>
    public int MaxPlacesPerUserPerEvent { get; set; } = 100;

    public TimeSpan ReservationHold => TimeSpan.FromMinutes(ReservationMinutes);
}
