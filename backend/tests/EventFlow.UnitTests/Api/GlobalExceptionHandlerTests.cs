using System.Text.Json;
using EventFlow.Api.Infrastructure.Errors;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Api;

public class GlobalExceptionHandlerTests
{
    private readonly GlobalExceptionHandler _handler = new(NullLogger<GlobalExceptionHandler>.Instance);

    private static DefaultHttpContext NewContext()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-42" };
        context.Request.Path = "/api/v1/bookings";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static JsonElement ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return JsonDocument.Parse(context.Response.Body).RootElement;
    }

    [Fact]
    public async Task Domain_exception_returns_its_code_message_and_mapped_status()
    {
        var context = NewContext();
        var exception = new DomainException(ErrorCodes.TicketSoldOut, "The selected ticket is sold out.");

        var handled = await _handler.TryHandleAsync(context, exception, CancellationToken.None);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(422);
        context.Response.ContentType.Should().StartWith(ApiProblems.ContentType);
        var body = ReadBody(context);
        body.GetProperty("code").GetString().Should().Be(ErrorCodes.TicketSoldOut);
        body.GetProperty("detail").GetString().Should().Be("The selected ticket is sold out.");
        body.GetProperty("traceId").GetString().Should().Be("trace-42");
        body.GetProperty("status").GetInt32().Should().Be(422);
    }

    [Fact]
    public async Task Domain_exception_type_controls_status()
    {
        var context = NewContext();
        var exception = new DomainException(ErrorCodes.ForbiddenEventAccess, "No access.", ErrorType.Forbidden);

        await _handler.TryHandleAsync(context, exception, CancellationToken.None);

        context.Response.StatusCode.Should().Be(403);
        ReadBody(context).GetProperty("code").GetString().Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public async Task Unexpected_exception_returns_generic_500_without_leaking_details()
    {
        var context = NewContext();
        var exception = new InvalidOperationException("Connection string Password=hunter2 failed");

        await _handler.TryHandleAsync(context, exception, CancellationToken.None);

        context.Response.StatusCode.Should().Be(500);
        var body = ReadBody(context);
        body.GetProperty("code").GetString().Should().Be(ErrorCodes.InternalError);
        body.GetProperty("traceId").GetString().Should().Be("trace-42");
        body.GetRawText().Should().NotContain("hunter2").And.NotContain(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task Client_abort_is_not_reported_as_server_error()
    {
        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        var context = NewContext();
        context.RequestAborted = aborted.Token;

        var handled = await _handler.TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(499);
        context.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public void Domain_exception_requires_a_code()
    {
        var act = () => new DomainException(" ", "message");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Domain_exception_field_errors_are_returned()
    {
        var context = NewContext();
        var exception = new DomainException(
            ErrorCodes.ValidationFailed,
            "The account could not be created.",
            ErrorType.Validation,
            new Dictionary<string, string[]> { ["password"] = ["Passwords must have at least one digit."] });

        await _handler.TryHandleAsync(context, exception, CancellationToken.None);

        context.Response.StatusCode.Should().Be(400);
        ReadBody(context).GetProperty("errors").GetProperty("password")[0].GetString()
            .Should().Be("Passwords must have at least one digit.");
    }
}
