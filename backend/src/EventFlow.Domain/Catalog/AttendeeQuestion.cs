using EventFlow.Domain.Inventory;

namespace EventFlow.Domain.Catalog;

/// <summary>A question an organizer asks each attendee (or the booker), FR-ATT-04/06.</summary>
public sealed class AttendeeQuestion
{
    public const int LabelMinLength = 2;
    public const int LabelMaxLength = 120;
    public const int HelpTextMaxLength = 300;
    public const int OptionMaxLength = 80;
    public const int MinOptions = 2;
    public const int MaxOptions = 20;
    public const int ShortTextMaxLength = 200;
    public const int LongTextMaxLength = 2000;

    private AttendeeQuestion()
    {
        // for EF Core
    }

    internal AttendeeQuestion(Guid formId, Values values, int sortOrder)
    {
        FormId = formId;
        Apply(values, sortOrder);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid FormId { get; private set; }

    public string Label { get; private set; } = string.Empty;

    public string? HelpText { get; private set; }

    public QuestionType Type { get; private set; }

    public bool IsRequired { get; private set; }

    /// <summary>The choices, for single- and multiple-choice questions; empty otherwise.</summary>
    public List<string> Options { get; private set; } = [];

    /// <summary>Number questions: optional bounds.</summary>
    public decimal? MinValue { get; private set; }

    public decimal? MaxValue { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Removed from the form after people answered it; kept so their answers stay meaningful.</summary>
    public bool IsRetired { get; private set; }

    public bool HasOptions => Type is QuestionType.SingleChoice or QuestionType.MultipleChoice;

    /// <summary>Longest stored text answer.</summary>
    public int MaxTextLength => Type == QuestionType.LongText ? LongTextMaxLength : ShortTextMaxLength;

    internal void Apply(Values v, int sortOrder)
    {
        Label = v.Label;
        HelpText = v.HelpText;
        Type = v.Type;
        IsRequired = v.IsRequired;
        Options = [.. v.Options];
        MinValue = v.MinValue;
        MaxValue = v.MaxValue;
        SortOrder = sortOrder;
    }

    internal void Retire() => IsRetired = true;

    /// <summary>A question's validated, normalized fields.</summary>
    internal sealed record Values(
        string Label, string? HelpText, QuestionType Type, bool IsRequired, IReadOnlyList<string> Options, decimal? MinValue, decimal? MaxValue);

    internal static Values? Validate(QuestionDetails q, string at, Action<string, string> fail)
    {
        var failed = false;
        void Fail(string field, string message)
        {
            failed = true;
            fail(field, message);
        }

        var label = InventoryValidation.Text(q.Label, LabelMinLength, LabelMaxLength, $"{at}.label", "The question", Fail, required: true);
        var help = InventoryValidation.Text(q.HelpText, 0, HelpTextMaxLength, $"{at}.helpText", "The help text", Fail, required: false);
        if (q.Type is null || !Enum.IsDefined(q.Type.Value))
        {
            Fail($"{at}.type", "Choose ShortText, LongText, Number, SingleChoice, MultipleChoice or Checkbox.");
            return null;
        }
        var type = q.Type.Value;

        var options = (q.Options ?? []).Select(o => o?.Trim() ?? string.Empty).ToList();
        if (type is QuestionType.SingleChoice or QuestionType.MultipleChoice)
        {
            if (options.Count is < MinOptions or > MaxOptions)
            {
                Fail($"{at}.options", $"Give {MinOptions}-{MaxOptions} choices.");
            }
            else if (options.Any(o => o.Length is 0 or > OptionMaxLength))
            {
                Fail($"{at}.options", $"Each choice needs 1-{OptionMaxLength} characters.");
            }
            else if (options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            {
                Fail($"{at}.options", "Each choice must be different.");
            }
        }
        else if (options.Count > 0)
        {
            Fail($"{at}.options", "Only choice questions have choices.");
        }

        if (type == QuestionType.Number)
        {
            if (q.MinValue is { } min && q.MaxValue is { } max && min > max)
            {
                Fail($"{at}.maxValue", "Must be at least the minimum.");
            }
        }
        else if (q.MinValue is not null || q.MaxValue is not null)
        {
            Fail($"{at}.minValue", "Only number questions have a minimum and maximum.");
        }

        return failed
            ? null
            : new Values(label!, help, type, q.IsRequired, type is QuestionType.SingleChoice or QuestionType.MultipleChoice ? options : [],
                type == QuestionType.Number ? q.MinValue : null, type == QuestionType.Number ? q.MaxValue : null);
    }
}
