using EventFlow.Application.Bookings;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Bookings;

public sealed class BookingOptionsValidator : IValidateOptions<BookingOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.ReservationMinutes is < 1 or > BookingOptions.MaxReservationMinutes
            ? ValidateOptionsResult.Fail($"Bookings:ReservationMinutes must be between 1 and {BookingOptions.MaxReservationMinutes}.")
            : ValidateOptionsResult.Success;
    }
}
