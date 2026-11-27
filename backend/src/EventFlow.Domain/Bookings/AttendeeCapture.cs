using System.Globalization;
using System.Text.Json;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Bookings;

/// <summary>An answer as submitted: one value, or several for a multiple-choice question.</summary>
public sealed record AnswerInput(Guid QuestionId, IReadOnlyList<string> Values);

/// <summary>Details submitted for one attendee, on the line (place) given by LineIndex.</summary>
public sealed record AttendeeSubmission(int LineIndex, string? FullName, string? Email, string? Phone, IReadOnlyList<AnswerInput>? Answers);

/// <summary>The signed-in person making the booking, from their account.</summary>
public sealed record Booker(Guid UserId, string FullName, string Email);

/// <summary>
/// Turns submitted attendee details into one attendee per place (FR-ATT-01..04), following the
/// event's attendee form. Booker only: at most one submission (for the lead attendee, who may be
/// someone else); missing name and email fall back to the booker's account, and that person stands
/// for every place. Every attendee: exactly one submission per place, each with name and email.
/// Answers are checked against the active questions and stored normalized.
/// </summary>
public static class AttendeeCapture
{
    public static IReadOnlyList<AttendeeDraft> Build(
        AttendeeDetailsMode mode,
        IReadOnlyList<AttendeeQuestion> questions,
        Booker booker,
        IReadOnlyList<int> lineQuantities,
        IReadOnlyList<AttendeeSubmission>? submissions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(booker);
        ArgumentNullException.ThrowIfNull(lineQuantities);
        var given = submissions ?? [];
        var active = questions.Where(q => !q.IsRetired).ToDictionary(q => q.Id);

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        var drafts = new List<AttendeeDraft>();
        if (mode == AttendeeDetailsMode.BookerOnly)
        {
            if (given.Count > 1)
            {
                Fail("attendees", "This event asks only for the booker's details: send at most one attendee.");
            }
            var lead = given.Count == 1 ? given[0] : null;
            var name = Clean(lead?.FullName) ?? booker.FullName;
            var email = Clean(lead?.Email) ?? booker.Email;
            var answers = Answers(active, lead?.Answers, "attendees[0]", Fail);
            var userId = SamePerson(email, booker) ? booker.UserId : (Guid?)null;
            var first = true;
            for (var line = 0; line < lineQuantities.Count; line++)
            {
                for (var place = 0; place < lineQuantities[line]; place++)
                {
                    // Answers belong to the person who gave them, recorded once.
                    drafts.Add(new AttendeeDraft(line, name, email, Clean(lead?.Phone), userId, first ? answers : []));
                    first = false;
                }
            }
        }
        else
        {
            for (var line = 0; line < lineQuantities.Count; line++)
            {
                var count = given.Count(s => s.LineIndex == line);
                if (count != lineQuantities[line])
                {
                    Fail($"lines[{line}]", $"Give the details of each attendee: {lineQuantities[line]} needed, {count} given.");
                }
            }
            for (var i = 0; i < given.Count; i++)
            {
                var s = given[i];
                var at = $"attendees[{i}]";
                if (s.LineIndex < 0 || s.LineIndex >= lineQuantities.Count)
                {
                    Fail($"{at}.lineIndex", "Refers to a line that does not exist.");
                }
                var name = Clean(s.FullName);
                var email = Clean(s.Email);
                if (name is null)
                {
                    Fail($"{at}.fullName", "Enter the attendee's name.");
                }
                if (email is null)
                {
                    Fail($"{at}.email", "Enter the attendee's email address.");
                }
                var answers = Answers(active, s.Answers, at, Fail);
                drafts.Add(new AttendeeDraft(
                    s.LineIndex, name ?? string.Empty, email ?? string.Empty, Clean(s.Phone),
                    email is not null && SamePerson(email, booker) ? booker.UserId : null, answers));
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Some attendee details are missing or invalid.", ErrorType.Validation, errors);
        }
        // Name, email and phone formats are checked by Booking.Create, with the same field names.
        return drafts.OrderBy(d => d.LineIndex).ToList();
    }

    private static List<AnswerDraft> Answers(
        Dictionary<Guid, AttendeeQuestion> questions, IReadOnlyList<AnswerInput>? inputs, string at, Action<string, string> fail)
    {
        var result = new List<AnswerDraft>();
        var byQuestion = new Dictionary<Guid, AnswerInput>();
        foreach (var input in inputs ?? [])
        {
            if (!questions.ContainsKey(input.QuestionId))
            {
                fail($"{at}.answers", "Answers a question this event does not ask.");
            }
            else if (!byQuestion.TryAdd(input.QuestionId, input))
            {
                fail($"{at}.answers.{input.QuestionId}", "Answered twice.");
            }
        }

        foreach (var q in questions.Values.OrderBy(q => q.SortOrder))
        {
            var field = $"{at}.answers.{q.Id}";
            var values = byQuestion.TryGetValue(q.Id, out var input)
                ? (input.Values ?? []).Select(v => v?.Trim() ?? string.Empty).Where(v => v.Length > 0).ToList()
                : [];
            if (values.Count == 0)
            {
                if (q.IsRequired)
                {
                    fail(field, q.Type == QuestionType.Checkbox ? "This must be ticked." : "Please answer this question.");
                }
                continue;
            }
            if (q.Type != QuestionType.MultipleChoice && values.Count > 1)
            {
                fail(field, "Give a single answer.");
                continue;
            }
            if (Normalize(q, values, out var problem) is { } value)
            {
                result.Add(new AnswerDraft(q.Id, q.Label, value));
            }
            else if (problem is not null)
            {
                fail(field, problem);
            }
        }
        return result;
    }

    /// <summary>The value to store, or null with a problem (or null without one: nothing to store).</summary>
    private static string? Normalize(AttendeeQuestion q, List<string> values, out string? problem)
    {
        problem = null;
        var value = values[0];
        switch (q.Type)
        {
            case QuestionType.ShortText:
            case QuestionType.LongText:
                if (value.Length > q.MaxTextLength)
                {
                    problem = $"At most {q.MaxTextLength:N0} characters.";
                    return null;
                }
                return value;

            case QuestionType.Number:
                if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                {
                    problem = "Enter a number.";
                    return null;
                }
                if ((q.MinValue is { } min && number < min) || (q.MaxValue is { } max && number > max))
                {
                    problem = (q.MinValue, q.MaxValue) switch
                    {
                        ({ } lo, { } hi) => $"Enter a number from {lo.ToString(CultureInfo.InvariantCulture)} to {hi.ToString(CultureInfo.InvariantCulture)}.",
                        ({ } lo, null) => $"Enter at least {lo.ToString(CultureInfo.InvariantCulture)}.",
                        (null, { } hi) => $"Enter at most {hi.ToString(CultureInfo.InvariantCulture)}.",
                        _ => "Out of range.",
                    };
                    return null;
                }
                return number.ToString("0.############################", CultureInfo.InvariantCulture); // "12.50" → "12.5"

            case QuestionType.SingleChoice:
                var choice = q.Options.FirstOrDefault(o => string.Equals(o, value, StringComparison.OrdinalIgnoreCase));
                if (choice is null)
                {
                    problem = "Choose one of the options.";
                }
                return choice;

            case QuestionType.MultipleChoice:
                var chosen = new List<string>();
                foreach (var v in values)
                {
                    var option = q.Options.FirstOrDefault(o => string.Equals(o, v, StringComparison.OrdinalIgnoreCase));
                    if (option is null)
                    {
                        problem = "Choose from the options.";
                        return null;
                    }
                    if (!chosen.Contains(option))
                    {
                        chosen.Add(option);
                    }
                }
                // Stored in the form's order, whatever order they were picked in.
                return JsonSerializer.Serialize(q.Options.Where(chosen.Contains).ToList());

            case QuestionType.Checkbox:
                if (!bool.TryParse(value, out var ticked))
                {
                    problem = "Answer true or false.";
                    return null;
                }
                if (q.IsRequired && !ticked)
                {
                    problem = "This must be ticked.";
                    return null;
                }
                return ticked ? "true" : "false";

            default:
                problem = "Unsupported question.";
                return null;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool SamePerson(string email, Booker booker) =>
        string.Equals(email, booker.Email, StringComparison.OrdinalIgnoreCase) && ContactRules.IsEmail(email);
}
