using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class AttendeeFormTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<Guid> NoneAnswered = [];

    private static Event Draft() => Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(), Now);

    internal static QuestionDetails Text(string label = "Company", bool required = false, Guid? id = null) =>
        new(id, label, null, QuestionType.ShortText, required);

    internal static QuestionDetails Choice(string label = "T-shirt size", Guid? id = null, QuestionType type = QuestionType.SingleChoice, params string[] options) =>
        new(id, label, "Unisex sizes.", type, true, options.Length == 0 ? ["S", "M", "L"] : options);

    private static (Event Event, AttendeeForm Form) With(params QuestionDetails[] questions)
    {
        var evt = Draft();
        var form = AttendeeForm.Default(evt.Id);
        form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee, questions), NoneAnswered);
        return (evt, form);
    }

    private static Dictionary<string, string[]> ErrorsOf(Action act) =>
        act.Should().Throw<DomainException>().Which.Errors.ToDictionary(e => e.Key, e => e.Value);

    [Fact]
    public void Every_event_starts_by_asking_only_for_the_booker()
    {
        var form = AttendeeForm.Default(Guid.NewGuid());

        form.Mode.Should().Be(AttendeeDetailsMode.BookerOnly);
        form.ActiveQuestions.Should().BeEmpty();
    }

    [Fact]
    public void Questions_are_stored_trimmed_and_in_order()
    {
        var (_, form) = With(
            Text("  Company  "),
            new QuestionDetails(null, "Years of experience", null, QuestionType.Number, false, MinValue: 0, MaxValue: 60),
            Choice(),
            new QuestionDetails(null, "I agree to the code of conduct", null, QuestionType.Checkbox, true));

        form.Mode.Should().Be(AttendeeDetailsMode.EveryAttendee);
        form.ActiveQuestions.Select(q => (q.Label, q.Type, q.SortOrder)).Should().Equal(
            ("Company", QuestionType.ShortText, 0), ("Years of experience", QuestionType.Number, 1),
            ("T-shirt size", QuestionType.SingleChoice, 2), ("I agree to the code of conduct", QuestionType.Checkbox, 3));
        form.ActiveQuestions[1].Should().Match<AttendeeQuestion>(q => q.MinValue == 0 && q.MaxValue == 60);
        form.ActiveQuestions[2].Options.Should().Equal("S", "M", "L");
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var evt = Draft();
        var form = AttendeeForm.Default(evt.Id);
        var details = new AttendeeFormDetails(null,
        [
            Text("X"),
            Choice("Size", options: ["S"]),
            Choice("Diet", options: ["Veg", "veg"]),
            new QuestionDetails(null, "Age", null, QuestionType.Number, false, MinValue: 10, MaxValue: 5),
            new QuestionDetails(null, "Company", null, QuestionType.ShortText, false, Options: ["A", "B"]),
            new QuestionDetails(null, "Notes", null, null, false),
            new QuestionDetails(Guid.NewGuid(), "Phone model", null, QuestionType.ShortText, false),
            new QuestionDetails(null, "Badge name", null, QuestionType.LongText, false, MinValue: 1),
            Text("size"),
        ]);

        ErrorsOf(() => form.Replace(evt, details, NoneAnswered)).Keys.Should().BeEquivalentTo(
            "attendeeDetails", "questions[0].label", "questions[1].options", "questions[2].options", "questions[3].maxValue",
            "questions[4].options", "questions[5].type", "questions[6].id", "questions[7].minValue", "questions[8].label");
        form.ActiveQuestions.Should().BeEmpty("nothing changes when anything is wrong");
    }

    [Fact]
    public void At_most_ten_questions()
    {
        var evt = Draft();
        var tooMany = Enumerable.Range(1, AttendeeForm.MaxQuestions + 1).Select(i => Text($"Question {i}")).ToList();

        ErrorsOf(() => AttendeeForm.Default(evt.Id).Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.BookerOnly, tooMany), NoneAnswered))
            .Should().ContainKey("questions");
    }

    [Fact]
    public void Kept_questions_keep_their_id_and_unanswered_removed_ones_are_deleted()
    {
        var (evt, form) = With(Text("Company"), Choice());
        var company = form.ActiveQuestions[0];
        var size = form.ActiveQuestions[1];

        form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.BookerOnly, [Text("Organisation", id: company.Id), Text("Job title")]), NoneAnswered);

        form.ActiveQuestions.Select(q => q.Label).Should().Equal("Organisation", "Job title");
        form.ActiveQuestions[0].Id.Should().Be(company.Id);
        form.Questions.Should().NotContain(size);
    }

    [Fact]
    public void Answered_questions_are_retired_not_deleted_and_cannot_change_type()
    {
        var (evt, form) = With(Text("Company"), Choice());
        var company = form.ActiveQuestions[0];
        var size = form.ActiveQuestions[1];
        var answered = new HashSet<Guid> { company.Id, size.Id };

        ErrorsOf(() => form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee,
            [new QuestionDetails(company.Id, "Company", null, QuestionType.LongText, false)]), answered))
            .Should().ContainKey("questions[0].type");

        form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee, [Text("Company", id: company.Id)]), answered);

        form.ActiveQuestions.Should().ContainSingle().Which.Id.Should().Be(company.Id);
        size.IsRetired.Should().BeTrue();
        form.Questions.Should().Contain(size, "its answers still refer to it");
        // A retired question cannot be brought back by id; add it again as a new question.
        ErrorsOf(() => form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee, [Choice(id: size.Id)]), answered))
            .Should().ContainKey("questions[0].id");
    }
}
