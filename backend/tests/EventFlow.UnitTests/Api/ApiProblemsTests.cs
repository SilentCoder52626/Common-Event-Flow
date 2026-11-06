using EventFlow.Api.Infrastructure.Errors;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EventFlow.UnitTests.Api;

public class ApiProblemsTests
{
    private static DefaultHttpContext NewContext(string path = "/api/v1/things")
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        context.Request.Path = path;
        return context;
    }

    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.BusinessRule, 422)]
    public void Error_types_map_to_http_status(ErrorType type, int expected)
        => ErrorTypeStatusMapper.ToStatusCode(type).Should().Be(expected);

    [Fact]
    public void Every_error_type_is_mapped()
    {
        foreach (var type in Enum.GetValues<ErrorType>())
        {
            var act = () => ErrorTypeStatusMapper.ToStatusCode(type);
            act.Should().NotThrow();
        }
    }

    [Fact]
    public void Enrich_adds_default_code_trace_id_and_instance()
    {
        var context = NewContext("/api/v1/missing");
        var problem = new ProblemDetails { Status = 404 };

        ApiProblems.Enrich(problem, context);

        problem.Extensions[ApiProblems.CodeKey].Should().Be(ErrorCodes.NotFound);
        problem.Extensions[ApiProblems.TraceIdKey].Should().Be("trace-1");
        problem.Instance.Should().Be("/api/v1/missing");
    }

    [Fact]
    public void Enrich_keeps_an_existing_code_but_overrides_trace_id()
    {
        var problem = new ProblemDetails { Status = 422 };
        problem.Extensions[ApiProblems.CodeKey] = ErrorCodes.TicketSoldOut;
        problem.Extensions[ApiProblems.TraceIdKey] = "framework-generated";

        ApiProblems.Enrich(problem, NewContext());

        problem.Extensions[ApiProblems.CodeKey].Should().Be(ErrorCodes.TicketSoldOut);
        problem.Extensions[ApiProblems.TraceIdKey].Should().Be("trace-1");
    }

    [Fact]
    public void Enrich_falls_back_to_response_status_when_problem_has_none()
    {
        var context = NewContext();
        context.Response.StatusCode = 405;
        var problem = new ProblemDetails();

        ApiProblems.Enrich(problem, context);

        problem.Status.Should().Be(405);
        problem.Extensions[ApiProblems.CodeKey].Should().Be(ErrorCodes.MethodNotAllowed);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(503)]
    public void Server_errors_default_to_internal_error_code(int status)
        => ApiProblems.DefaultCodeFor(status).Should().Be(ErrorCodes.InternalError);

    [Fact]
    public void Validation_failures_are_grouped_by_field_without_duplicates()
    {
        var failures = new List<ValidationFailure>
        {
            new("Email", "Email is required."),
            new("Email", "Email is required."),
            new("Email", "Email is invalid."),
            new("Password", "Password is too short."),
            new("", "Request is invalid."),
        };

        var problem = ApiProblems.FromValidationFailures(failures, NewContext(), 400);

        problem.Status.Should().Be(400);
        problem.Extensions[ApiProblems.CodeKey].Should().Be(ErrorCodes.ValidationFailed);
        problem.Extensions[ApiProblems.TraceIdKey].Should().Be("trace-1");
        problem.Errors["email"].Should().Equal("Email is required.", "Email is invalid.");
        problem.Errors["password"].Should().Equal("Password is too short.");
        problem.Errors["general"].Should().Equal("Request is invalid.");
    }

    [Fact]
    public void Create_with_field_errors_returns_validation_problem_with_camel_case_fields()
    {
        var errors = new Dictionary<string, string[]> { ["Password"] = ["Too short."] };

        var problem = ApiProblems.Create(NewContext(), 400, ErrorCodes.ValidationFailed, "Invalid.", errors);

        problem.Should().BeOfType<HttpValidationProblemDetails>()
            .Which.Errors["password"].Should().Equal("Too short.");
        problem.Extensions[ApiProblems.CodeKey].Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Create_without_field_errors_returns_plain_problem()
        => ApiProblems.Create(NewContext(), 409, ErrorCodes.Conflict, "Conflict.")
            .Should().NotBeOfType<HttpValidationProblemDetails>();
}
