namespace EventFlow.Domain.Bookings;

/// <summary>
/// An attendee's answer to a custom question (PRD AttendeeResponse). Keeps the question's wording
/// at the time, so renaming the question later does not change what was answered.
/// </summary>
public sealed class AttendeeAnswer
{
    /// <summary>Long text, or a multiple-choice list as a JSON array.</summary>
    public const int ValueMaxLength = 4000;

    private AttendeeAnswer()
    {
        // for EF Core
    }

    internal AttendeeAnswer(Guid attendeeId, AnswerDraft draft)
    {
        AttendeeId = attendeeId;
        QuestionId = draft.QuestionId;
        QuestionLabel = draft.QuestionLabel;
        Value = draft.Value;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid AttendeeId { get; private set; }

    public Guid QuestionId { get; private set; }

    public string QuestionLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Normalized: trimmed text; numbers in invariant form ("12.5"); the exact choice text; a JSON
    /// array of choices for multiple choice; "true"/"false" for a checkbox.
    /// </summary>
    public string Value { get; private set; } = string.Empty;
}

/// <summary>A validated answer, ready to store.</summary>
public sealed record AnswerDraft(Guid QuestionId, string QuestionLabel, string Value);
