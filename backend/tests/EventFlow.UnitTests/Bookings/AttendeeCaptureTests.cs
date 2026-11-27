using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.UnitTests.Catalog;
using FluentAssertions;

namespace EventFlow.UnitTests.Bookings;

public class AttendeeCaptureTests
{
    private static readonly Booker Asha = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Asha Rai", "asha@example.com");

    /// <summary>Company (optional text), T-shirt size (required choice), Age (number 18-99), Diet (multiple), Code of conduct (required tick).</summary>
    private static IReadOnlyList<AttendeeQuestion> Questions()
    {
        var evt = Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(), DateTimeOffset.UtcNow);
        var form = AttendeeForm.Default(evt.Id);
        form.Replace(evt, new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee,
        [
            AttendeeFormTests.Text("Company"),
            AttendeeFormTests.Choice(),
            new QuestionDetails(null, "Age", null, QuestionType.Number, false, MinValue: 18, MaxValue: 99),
            AttendeeFormTests.Choice("Diet", type: QuestionType.MultipleChoice, options: ["Vegetarian", "Vegan", "Gluten-free"]) with { IsRequired = false },
            new QuestionDetails(null, "I agree to the code of conduct", null, QuestionType.Checkbox, true),
        ]), new HashSet<Guid>());
        return form.ActiveQuestions;
    }

    private static readonly IReadOnlyList<AttendeeQuestion> Form = Questions();

    private static Guid Q(string label) => Form.Single(q => q.Label == label).Id;

    private static List<AnswerInput> Complete(string size = "M") =>
        [new(Q("T-shirt size"), [size]), new(Q("I agree to the code of conduct"), ["true"])];

    private static Dictionary<string, string[]> ErrorsOf(Func<object> act) =>
        act.Should().Throw<DomainException>().Which.Errors.ToDictionary(e => e.Key, e => e.Value);

    // ---- Booker only ----------------------------------------------------------------------------

    [Fact]
    public void Booker_only_fills_every_place_with_the_booker_and_records_answers_once()
    {
        var drafts = AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, Form, Asha, [2, 1],
            [new AttendeeSubmission(0, null, null, "+977 9800000000", Complete())]);

        drafts.Should().HaveCount(3);
        drafts.Select(d => d.LineIndex).Should().Equal(0, 0, 1);
        drafts.Should().OnlyContain(d => d.FullName == "Asha Rai" && d.Email == "asha@example.com" && d.UserId == Asha.UserId);
        drafts[0].Answers.Should().HaveCount(2);
        drafts.Skip(1).Should().OnlyContain(d => d.Answers!.Count == 0);
    }

    [Fact]
    public void Booker_only_without_questions_needs_no_submission_at_all()
    {
        var drafts = AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, [], Asha, [3], null);

        drafts.Should().HaveCount(3).And.OnlyContain(d => d.FullName == "Asha Rai");
    }

    [Fact]
    public void Booker_only_can_name_someone_else_as_the_lead_attendee()
    {
        var drafts = AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, [], Asha, [2],
            [new AttendeeSubmission(0, "Bikash Thapa", "bikash@example.com", null, null)]);

        drafts.Should().OnlyContain(d => d.FullName == "Bikash Thapa" && d.UserId == null, "only the booker's own email links their account");
    }

    [Fact]
    public void Booker_only_accepts_one_submission_and_still_needs_required_answers()
    {
        ErrorsOf(() => AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, Form, Asha, [2],
                [new AttendeeSubmission(0, null, null, null, Complete()), new AttendeeSubmission(0, null, null, null, Complete())]))
            .Should().ContainKey("attendees");
        ErrorsOf(() => AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, Form, Asha, [2], null))
            .Keys.Should().BeEquivalentTo($"attendees[0].answers.{Q("T-shirt size")}", $"attendees[0].answers.{Q("I agree to the code of conduct")}");
    }

    // ---- Every attendee ------------------------------------------------------------------------

    [Fact]
    public void Every_attendee_needs_one_complete_submission_per_place()
    {
        var drafts = AttendeeCapture.Build(AttendeeDetailsMode.EveryAttendee, Form, Asha, [1, 1],
        [
            new AttendeeSubmission(1, "Bikash Thapa", "bikash@example.com", null, Complete("L")),
            new AttendeeSubmission(0, " Asha Rai ", "ASHA@example.com", null, Complete()),
        ]);

        drafts.Select(d => (d.LineIndex, d.FullName)).Should().Equal((0, "Asha Rai"), (1, "Bikash Thapa"));
        drafts[0].UserId.Should().Be(Asha.UserId, "the booker's own email, in any case");
        drafts[1].UserId.Should().BeNull();
        drafts.Should().OnlyContain(d => d.Answers!.Count == 2);
    }

    [Fact]
    public void Missing_people_and_details_are_reported_by_line_and_attendee()
    {
        ErrorsOf(() => AttendeeCapture.Build(AttendeeDetailsMode.EveryAttendee, Form, Asha, [2, 1],
        [
            new AttendeeSubmission(0, "", "", null, Complete()),
            new AttendeeSubmission(5, "Bikash Thapa", "bikash@example.com", null, Complete()),
        ])).Keys.Should().BeEquivalentTo("lines[0]", "lines[1]", "attendees[0].fullName", "attendees[0].email", "attendees[1].lineIndex");
    }

    // ---- Answers --------------------------------------------------------------------------------

    private static IReadOnlyList<AnswerDraft> AnswersFor(params AnswerInput[] answers) =>
        AttendeeCapture.Build(AttendeeDetailsMode.EveryAttendee, Form, Asha, [1],
            [new AttendeeSubmission(0, "Asha Rai", "asha@example.com", null, answers)])[0].Answers!;

    [Fact]
    public void Answers_are_normalized_and_keep_the_question_wording()
    {
        var answers = AnswersFor(
            new(Q("Company"), ["  Leapfrog  "]),
            new(Q("T-shirt size"), ["m"]),
            new(Q("Age"), ["30.50"]),
            new(Q("Diet"), ["vegan", "Vegetarian", "Vegan"]),
            new(Q("I agree to the code of conduct"), ["TRUE"]));

        answers.ToDictionary(a => a.QuestionLabel, a => a.Value).Should().Equal(new Dictionary<string, string>
        {
            ["Company"] = "Leapfrog",
            ["T-shirt size"] = "M", // the option's own spelling
            ["Age"] = "30.5",
            ["Diet"] = "[\"Vegetarian\",\"Vegan\"]", // the form's order, no repeats
            ["I agree to the code of conduct"] = "true",
        });
    }

    [Fact]
    public void Optional_questions_may_be_skipped()
    {
        AnswersFor(Complete().ToArray()).Select(a => a.QuestionLabel).Should().BeEquivalentTo("T-shirt size", "I agree to the code of conduct");
    }

    [Theory]
    [InlineData("T-shirt size", "XXL", "Choose one of the options.")]
    [InlineData("Age", "seventeen", "Enter a number.")]
    [InlineData("Age", "17", "Enter a number from 18 to 99.")]
    [InlineData("Diet", "Keto", "Choose from the options.")]
    [InlineData("I agree to the code of conduct", "false", "This must be ticked.")]
    [InlineData("I agree to the code of conduct", "yes", "Answer true or false.")]
    public void Wrong_answers_say_what_is_wrong(string question, string value, string message)
    {
        var answers = Complete().Where(a => a.QuestionId != Q(question)).Append(new AnswerInput(Q(question), [value])).ToList();

        ErrorsOf(() => AttendeeCapture.Build(AttendeeDetailsMode.EveryAttendee, Form, Asha, [1],
                [new AttendeeSubmission(0, "Asha Rai", "asha@example.com", null, answers)]))
            [$"attendees[0].answers.{Q(question)}"].Should().Equal(message);
    }

    [Fact]
    public void Unknown_repeated_multi_valued_and_overlong_answers_are_refused()
    {
        var errors = ErrorsOf(() => AttendeeCapture.Build(AttendeeDetailsMode.EveryAttendee, Form, Asha, [1],
        [
            new AttendeeSubmission(0, "Asha Rai", "asha@example.com", null,
            [
                .. Complete(),
                new(Guid.NewGuid(), ["?"]),
                new(Q("T-shirt size"), ["S"]),
                new(Q("Age"), ["20", "30"]),
                new(Q("Company"), [new string('x', AttendeeQuestion.ShortTextMaxLength + 1)]),
            ]),
        ]));

        errors.Keys.Should().BeEquivalentTo(
            "attendees[0].answers", $"attendees[0].answers.{Q("T-shirt size")}", $"attendees[0].answers.{Q("Age")}", $"attendees[0].answers.{Q("Company")}");
    }

    [Fact]
    public void The_result_creates_a_valid_booking()
    {
        var drafts = AttendeeCapture.Build(AttendeeDetailsMode.BookerOnly, Form, Asha, [2], [new AttendeeSubmission(0, null, null, null, Complete())]);

        var booking = Booking.Create(BookingTests.Draft(quantity: 2, attendees: drafts), DateTimeOffset.UtcNow, TimeSpan.FromMinutes(15)).Booking;

        booking.Attendees.Should().HaveCount(2);
        booking.Attendees[0].Answers.Should().HaveCount(2);
    }
}
