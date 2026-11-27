using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

public sealed record QuestionResponse(
    Guid Id, string Label, string? HelpText, QuestionType Type, bool IsRequired, IReadOnlyList<string> Options,
    decimal? MinValue, decimal? MaxValue)
{
    public static QuestionResponse From(QuestionView q) =>
        new(q.Id, q.Label, q.HelpText, q.Type, q.IsRequired, q.Options, q.MinValue, q.MaxValue);
}

public sealed record AttendeeFormResponse(
    Guid EventId,
    AttendeeDetailsMode AttendeeDetails,
    IReadOnlyList<QuestionResponse> Questions,
    IReadOnlyList<QuestionResponse> RetiredQuestions,
    string Version)
{
    public static AttendeeFormResponse From(AttendeeFormView v) => new(
        v.EventId, v.AttendeeDetails, v.Questions.Select(QuestionResponse.From).ToList(),
        v.RetiredQuestions.Select(QuestionResponse.From).ToList(), v.Version);
}

public sealed record PublicAttendeeFormResponse(AttendeeDetailsMode AttendeeDetails, IReadOnlyList<QuestionResponse> Questions)
{
    public static PublicAttendeeFormResponse From(PublicAttendeeFormView v) =>
        new(v.AttendeeDetails, v.Questions.Select(QuestionResponse.From).ToList());
}

/// <summary>The whole form: mode plus every question in order. Omitted questions are removed (or retired once answered).</summary>
public sealed class ReplaceAttendeeFormRequest
{
    public Guid EventId { get; set; }

    /// <summary>The form's "version" from your last read ("0" for a form never saved).</summary>
    public string? Version { get; set; }

    public AttendeeDetailsMode? AttendeeDetails { get; set; }

    public List<QuestionRequest>? Questions { get; set; }

    public AttendeeFormDetails ToDetails() => new(
        AttendeeDetails,
        (Questions ?? []).Select(q => new QuestionDetails(q.Id, q.Label, q.HelpText, q.Type, q.IsRequired, q.Options, q.MinValue, q.MaxValue)).ToList());
}

public sealed class QuestionRequest
{
    /// <summary>An existing question's id to keep it (and its answers); empty for a new question.</summary>
    public Guid? Id { get; set; }

    public string? Label { get; set; }
    public string? HelpText { get; set; }
    public QuestionType? Type { get; set; }
    public bool IsRequired { get; set; }

    /// <summary>Choice questions only: 2-20 different choices.</summary>
    public List<string>? Options { get; set; }

    /// <summary>Number questions only.</summary>
    public decimal? MinValue { get; set; }

    public decimal? MaxValue { get; set; }
}

public sealed class GetAttendeeFormEndpoint : Endpoint<GetEventRequest, AttendeeFormResponse>
{
    private readonly IAttendeeFormService _forms;
    private readonly ICurrentUser _currentUser;

    public GetAttendeeFormEndpoint(IAttendeeFormService forms, ICurrentUser currentUser)
    {
        _forms = forms;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/attendee-form");
        Version(1);
        Description(b => b.WithTags("Organizer events").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Get the event's attendee form.";
            s.Description = "Whose details bookings collect and the custom questions. Every event starts with BookerOnly and no questions (version \"0\").";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(AttendeeFormResponse.From(await _forms.GetAsync(_currentUser.RequireUserId(), req.EventId, ct)), ct);
}

public sealed class ReplaceAttendeeFormEndpoint : Endpoint<ReplaceAttendeeFormRequest, AttendeeFormResponse>
{
    private readonly IAttendeeFormService _forms;
    private readonly ICurrentUser _currentUser;

    public ReplaceAttendeeFormEndpoint(IAttendeeFormService forms, ICurrentUser currentUser)
    {
        _forms = forms;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/attendee-form");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Replace the event's attendee form.";
            s.Description =
                "attendeeDetails: BookerOnly (the booker's details stand for every place, questions answered once) or " +
                $"EveryAttendee (name, email and answers per place). Up to {AttendeeForm.MaxQuestions} questions: ShortText, " +
                "LongText, Number (optional min/max), SingleChoice/MultipleChoice (2-20 options) or Checkbox (required = must " +
                "be ticked). Send existing questions with their id; omitted ones are deleted, or retired if already answered. " +
                "An answered question cannot change type. 409 STALE_VERSION if the form changed since you loaded it.";
        });
    }

    public override async Task HandleAsync(ReplaceAttendeeFormRequest req, CancellationToken ct) =>
        await Send.OkAsync(AttendeeFormResponse.From(
            await _forms.ReplaceAsync(_currentUser.RequireUserId(), req.EventId, req.ToDetails(), req.Version, ct)), ct);
}

/// <summary>Public: what a booking for this event must fill in.</summary>
public sealed class GetPublicAttendeeFormEndpoint : Endpoint<GetEventRequest, PublicAttendeeFormResponse>
{
    private readonly IEventDiscoveryService _discovery;

    public GetPublicAttendeeFormEndpoint(IEventDiscoveryService discovery) => _discovery = discovery;

    public override void Configure()
    {
        Get("/events/{eventId:guid}/attendee-form");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Events").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "The details and questions a booking asks for.";
            s.Description = "No sign-in needed. 404 unless the event is published.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(PublicAttendeeFormResponse.From(await _discovery.GetAttendeeFormAsync(req.EventId, ct)), ct);
}
