using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;

namespace EventFlow.Domain.Catalog;

/// <summary>Whose details a booking collects (FR-ATT-01/03).</summary>
public enum AttendeeDetailsMode
{
    /// <summary>The booker's name and email stand for every place; questions are answered once.</summary>
    BookerOnly,

    /// <summary>Name, email and answers for each place, e.g. for named badges or certificates.</summary>
    EveryAttendee,
}

/// <summary>Kinds of custom question (FR-ATT-06).</summary>
public enum QuestionType
{
    ShortText,
    LongText,
    Number,
    SingleChoice,
    MultipleChoice,

    /// <summary>A tick box, e.g. "I agree to the code of conduct". Required means it must be ticked.</summary>
    Checkbox,
}

/// <summary>What the organizer submits: the mode and the complete list of questions, in order.</summary>
public sealed record AttendeeFormDetails(AttendeeDetailsMode? Mode, IReadOnlyList<QuestionDetails>? Questions);

/// <summary>One question. Id: an existing question to keep (and update); null: a new one.</summary>
public sealed record QuestionDetails(
    Guid? Id,
    string? Label,
    string? HelpText,
    QuestionType? Type,
    bool IsRequired,
    IReadOnlyList<string>? Options = null,
    decimal? MinValue = null,
    decimal? MaxValue = null);

/// <summary>
/// An event's attendee form (FR-ATT-01..06): whose details are collected and the organizer's extra
/// questions. Its own record with its own version, so editing it never makes the event's details
/// look changed. Answered questions are never deleted: removing one retires it, so existing answers
/// keep their meaning.
/// </summary>
public sealed class AttendeeForm : AuditableEntity, IConcurrencyStamped
{
    public const int MaxQuestions = 10;

    private readonly List<AttendeeQuestion> _questions = [];

    private AttendeeForm()
    {
        // for EF Core
    }

    public Guid EventId { get; private set; }

    public AttendeeDetailsMode Mode { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    /// <summary>Every question ever on the form, retired ones included.</summary>
    public IReadOnlyList<AttendeeQuestion> Questions => _questions;

    /// <summary>The questions attendees are asked, in order.</summary>
    public IReadOnlyList<AttendeeQuestion> ActiveQuestions =>
        _questions.Where(q => !q.IsRetired).OrderBy(q => q.SortOrder).ToList();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>The form every event starts with: booker only, no questions.</summary>
    public static AttendeeForm Default(Guid eventId) => new() { EventId = eventId, Mode = AttendeeDetailsMode.BookerOnly };

    /// <summary>
    /// Replaces the mode and questions. Questions not in <paramref name="details"/> are deleted, or
    /// retired if <paramref name="answered"/> lists them. An answered question cannot change type.
    /// Throws VALIDATION_FAILED listing every problem.
    /// </summary>
    public void Replace(Event evt, AttendeeFormDetails details, IReadOnlySet<Guid> answered)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(answered);
        if (evt.Id != EventId)
        {
            throw new InvalidOperationException("A form belongs to exactly one event.");
        }
        InventoryValidation.EnsureEventEditable(evt, "The attendee form");

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        if (details.Mode is null || !Enum.IsDefined(details.Mode.Value))
        {
            Fail("attendeeDetails", "Choose BookerOnly or EveryAttendee.");
        }
        var incoming = details.Questions ?? [];
        if (incoming.Count > MaxQuestions)
        {
            Fail("questions", $"Ask at most {MaxQuestions} questions.");
        }

        var known = _questions.Where(q => !q.IsRetired).ToDictionary(q => q.Id);
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        var validated = new List<(AttendeeQuestion? Existing, AttendeeQuestion.Values Values)>();
        for (var i = 0; i < incoming.Count; i++)
        {
            var at = $"questions[{i}]";
            var q = incoming[i];
            AttendeeQuestion? existing = null;
            if (q.Id is { } id)
            {
                if (!known.TryGetValue(id, out existing))
                {
                    Fail($"{at}.id", "Unknown question. Leave the id empty to add a new one.");
                }
                else if (!ids.Add(id))
                {
                    Fail($"{at}.id", "This question appears twice.");
                }
            }
            // Checked on every label, so a repeat is found even if the first copy has other problems.
            var label = q.Label?.Trim();
            var repeated = !string.IsNullOrEmpty(label) && !labels.Add(label);
            var values = AttendeeQuestion.Validate(q, at, Fail);
            if (repeated)
            {
                Fail($"{at}.label", "Another question already asks this.");
            }
            if (values is null || repeated)
            {
                continue;
            }
            if (existing is not null && existing.Type != values.Type && answered.Contains(existing.Id))
            {
                Fail($"{at}.type", "People have already answered this question, so its type cannot change. Add a new question instead.");
            }
            validated.Add((existing, values));
        }
        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The attendee form has invalid fields.", ErrorType.Validation, errors);
        }

        Mode = details.Mode!.Value;
        var kept = validated.Where(v => v.Existing is not null).Select(v => v.Existing!.Id).ToHashSet();
        foreach (var dropped in known.Values.Where(q => !kept.Contains(q.Id)))
        {
            if (answered.Contains(dropped.Id))
            {
                dropped.Retire();
            }
            else
            {
                _questions.Remove(dropped);
            }
        }
        for (var i = 0; i < validated.Count; i++)
        {
            var (existing, values) = validated[i];
            if (existing is null)
            {
                _questions.Add(new AttendeeQuestion(Id, values, i));
            }
            else
            {
                existing.Apply(values, i);
            }
        }
    }
}
