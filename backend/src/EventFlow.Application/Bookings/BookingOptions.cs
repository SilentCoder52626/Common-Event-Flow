namespace EventFlow.Application.Bookings;

/// <summary>Booking settings ("Bookings" section).</summary>
public sealed class BookingOptions
{
    public const string SectionName = "Bookings";
    public const int MaxReservationMinutes = 120;

    /// <summary>How long unpaid places are held (PRD §7.4, open decision 2). Default 15 minutes.</summary>
    public int ReservationMinutes { get; set; } = 15;

    public TimeSpan ReservationHold => TimeSpan.FromMinutes(ReservationMinutes);
}
