using System.Globalization;
using System.Text;
using System.Text.Json;
using EventFlow.Domain.Common;

namespace EventFlow.Application.Reporting;

/// <summary>
/// The attendee list as CSV (RFC 4180) for spreadsheets: UTF-8 with a byte-order mark (so Excel reads
/// Nepali and other names correctly), times in the event's own zone, and one column per attendee-form
/// question. Values typed by attendees cannot run as formulas when the file is opened (CSV injection).
/// </summary>
public static class AttendeeCsv
{
    private static readonly string[] Fixed =
    [
        "Attendee", "Email", "Phone", "Admission", "Ticket code", "Ticket status", "Checked in at", "Booking", "Booking status",
        "Booked by", "Booked by email", "Booked at",
    ];

    public static byte[] Write(IReadOnlyList<AttendeeListItem> attendees, IReadOnlyList<(Guid Id, string Label)> questions, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(attendees);
        ArgumentNullException.ThrowIfNull(questions);
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        string Local(DateTimeOffset? utc) => utc is { } t ? TimeZoneInfo.ConvertTime(t, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";

        var csv = new StringBuilder();
        Row(csv, Fixed.Concat(questions.Select(q => q.Label)));
        foreach (var a in attendees)
        {
            var answers = a.Answers.ToDictionary(x => x.QuestionId, x => x.Answer);
            Row(csv, new[]
            {
                a.Name, a.Email, a.Phone ?? "", a.Admission, a.TicketCode ?? "", a.TicketStatus?.ToString() ?? "", Local(a.CheckedInAtUtc),
                a.BookingNumber, a.BookingStatus.ToString(), a.BookedByName, a.BookedByEmail, Local(a.BookedAtUtc),
            }.Concat(questions.Select(q => answers.GetValueOrDefault(q.Id, ""))));
        }
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    /// <summary>A stored answer as a person reads it: Yes/No, choices joined with commas.</summary>
    public static string Readable(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value == "true")
        {
            return "Yes";
        }
        if (value == "false")
        {
            return "No";
        }
        if (value.StartsWith('['))
        {
            try
            {
                return string.Join(", ", JsonSerializer.Deserialize<string[]>(value) ?? []);
            }
            catch (JsonException)
            {
                return value;
            }
        }
        return value;
    }

    private static void Row(StringBuilder csv, IEnumerable<string> cells)
    {
        csv.Append(string.Join(',', cells.Select(Cell))).Append("\r\n");
    }

    /// <summary>
    /// Quoted when needed; a value starting with =, +, -, @, tab or carriage return gets a leading
    /// apostrophe, so spreadsheets show it as text instead of evaluating it (OWASP CSV injection).
    /// </summary>
    public static string Cell(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return safe.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : safe;
    }
}
