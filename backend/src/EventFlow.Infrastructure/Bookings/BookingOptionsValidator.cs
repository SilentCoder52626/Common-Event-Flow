using EventFlow.Application.Bookings;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Bookings;

public sealed class BookingOptionsValidator : IValidateOptions<BookingOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.ReservationMinutes is < 1 or > BookingOptions.MaxReservationMinutes)
        {
            failures.Add($"Bookings:ReservationMinutes must be between 1 and {BookingOptions.MaxReservationMinutes}.");
        }
        if (options.MaxPlacesPerUserPerEvent is < 1 or > BookingOptions.MaxPlacesPerUserLimit)
        {
            failures.Add($"Bookings:MaxPlacesPerUserPerEvent must be between 1 and {BookingOptions.MaxPlacesPerUserLimit}.");
        }
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
