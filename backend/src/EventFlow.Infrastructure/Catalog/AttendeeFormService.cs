using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class AttendeeFormService : IAttendeeFormService
{
    /// <summary>The version of a form that has never been saved (every event starts with the default).</summary>
    public const string UnsavedVersion = "0";

    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly ILogger<AttendeeFormService> _logger;

    public AttendeeFormService(AppDbContext db, IEventAccessGuard access, IAuditTrail audit, ILogger<AttendeeFormService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _logger = logger;
    }

    public async Task<AttendeeFormView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.View, cancellationToken);
        var form = await LoadAsync(_db, eventId, tracked: false, cancellationToken);
        return ToView(form ?? AttendeeForm.Default(eventId), saved: form is not null);
    }

    public async Task<AttendeeFormView> ReplaceAsync(
        Guid organizerUserId, Guid eventId, AttendeeFormDetails details, string? version, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.EditDetails, cancellationToken);
        ArgumentNullException.ThrowIfNull(details);

        var evt = await _db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId, cancellationToken);
        var form = await LoadAsync(_db, eventId, tracked: true, cancellationToken);
        var current = form is null ? UnsavedVersion : form.ConcurrencyStamp.ToString("N");
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send the version you last loaded.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["version"] = ["Required: the form's 'version' from your last read."] });
        }
        if (version != current)
        {
            throw StaleVersion();
        }

        var isNew = form is null;
        form ??= AttendeeForm.Default(eventId);
        var before = isNew ? null : Snapshot(form);
        var questionIds = form.Questions.Select(q => q.Id).ToList();
        var answered = (await _db.AttendeeAnswers.AsNoTracking()
                .Where(a => questionIds.Contains(a.QuestionId))
                .Select(a => a.QuestionId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        form.Replace(evt, details, answered);
        if (isNew)
        {
            _db.AttendeeForms.Add(form);
        }
        else
        {
            _db.Entry(form).Property(f => f.ConcurrencyStamp).OriginalValue = Guid.ParseExact(version, "N");
            // A collection change alone does not mark the form modified; touch it so its version moves on.
            _db.Entry(form).State = EntityState.Modified;
        }
        _audit.Record(AuditActions.EventAttendeeFormChanged, nameof(AttendeeForm), form.Id, before, Snapshot(form));

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw StaleVersion();
        }
        catch (DbUpdateException) when (isNew)
        {
            // Someone else saved the first version of this form at the same moment.
            throw StaleVersion();
        }

        _logger.LogInformation("Attendee form of event {EventId} saved with {Count} questions", eventId, form.ActiveQuestions.Count);
        return ToView(form, saved: true);
    }

    internal static Task<AttendeeForm?> LoadAsync(AppDbContext db, Guid eventId, bool tracked, CancellationToken cancellationToken)
    {
        var forms = tracked ? db.AttendeeForms : db.AttendeeForms.AsNoTracking();
        return forms.Include(f => f.Questions).SingleOrDefaultAsync(f => f.EventId == eventId, cancellationToken);
    }

    private static AttendeeFormView ToView(AttendeeForm form, bool saved) => new(
        form.EventId,
        form.Mode,
        form.ActiveQuestions.Select(QuestionView.From).ToList(),
        form.Questions.Where(q => q.IsRetired).OrderBy(q => q.Label).Select(QuestionView.From).ToList(),
        saved ? form.ConcurrencyStamp.ToString("N") : UnsavedVersion);

    private static object Snapshot(AttendeeForm form) => new
    {
        form.Mode,
        Questions = form.ActiveQuestions.Select(q => new { q.Id, q.Label, q.Type, q.IsRequired, q.Options }).ToList(),
    };

    private static DomainException StaleVersion() => new(
        ErrorCodes.StaleVersion,
        "The attendee form was changed by someone else. Reload it and apply your changes again.",
        ErrorType.Conflict);
}
