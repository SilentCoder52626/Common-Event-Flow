using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Catalog;

/// <summary>An event's attendee form, for its organizer (FR-ATT-01..06). Failures throw DomainException.</summary>
public interface IAttendeeFormService
{
    Task<AttendeeFormView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the mode and the whole list of questions (in order). <paramref name="version"/> is
    /// the form's version from the last read; a stale one is STALE_VERSION. Removing an answered
    /// question retires it. Final (cancelled, completed) events cannot change.
    /// </summary>
    Task<AttendeeFormView> ReplaceAsync(
        Guid organizerUserId, Guid eventId, AttendeeFormDetails details, string? version, CancellationToken cancellationToken);
}

public sealed record QuestionView(
    Guid Id,
    string Label,
    string? HelpText,
    QuestionType Type,
    bool IsRequired,
    IReadOnlyList<string> Options,
    decimal? MinValue,
    decimal? MaxValue)
{
    public static QuestionView From(AttendeeQuestion q) =>
        new(q.Id, q.Label, q.HelpText, q.Type, q.IsRequired, q.Options.ToList(), q.MinValue, q.MaxValue);
}

/// <summary>Organizer view. RetiredQuestions were removed after people answered them. Version "0": never saved.</summary>
public sealed record AttendeeFormView(
    Guid EventId,
    AttendeeDetailsMode AttendeeDetails,
    IReadOnlyList<QuestionView> Questions,
    IReadOnlyList<QuestionView> RetiredQuestions,
    string Version);

/// <summary>What the booking page shows: whose details to ask for and which questions.</summary>
public sealed record PublicAttendeeFormView(AttendeeDetailsMode AttendeeDetails, IReadOnlyList<QuestionView> Questions);
