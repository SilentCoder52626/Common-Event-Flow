using EventFlow.Api.Infrastructure.Correlation;
using FluentAssertions;
using Microsoft.AspNetCore.Http;

namespace EventFlow.UnitTests.Api;

public class CorrelationIdTests
{
    [Theory]
    [InlineData("abc-123")]
    [InlineData("0HN7:00000001")]
    [InlineData("a.b_c-d")]
    public void Valid_incoming_id_is_reused(string incoming)
        => CorrelationId.Resolve(incoming).Should().Be(incoming);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("line\nbreak")]
    [InlineData("<script>")]
    [InlineData("ünicode")]
    public void Unsafe_or_missing_id_is_replaced(string? incoming)
    {
        var resolved = CorrelationId.Resolve(incoming);

        resolved.Should().NotBe(incoming);
        CorrelationId.IsValid(resolved).Should().BeTrue();
    }

    [Fact]
    public void Id_longer_than_max_length_is_replaced()
    {
        var tooLong = new string('a', CorrelationId.MaxLength + 1);

        CorrelationId.Resolve(tooLong).Should().NotBe(tooLong);
        CorrelationId.IsValid(new string('a', CorrelationId.MaxLength)).Should().BeTrue();
    }

    [Fact]
    public async Task Middleware_sets_trace_identifier_and_echoes_header()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationId.HeaderName] = "client-supplied-1";
        string? seenByNext = null;
        var middleware = new CorrelationIdMiddleware(ctx =>
        {
            seenByNext = ctx.TraceIdentifier;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        seenByNext.Should().Be("client-supplied-1");
        context.Response.Headers[CorrelationId.HeaderName].ToString().Should().Be("client-supplied-1");
    }

    [Fact]
    public async Task Middleware_generates_id_when_header_missing()
    {
        var context = new DefaultHttpContext();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        CorrelationId.IsValid(context.TraceIdentifier).Should().BeTrue();
        context.Response.Headers[CorrelationId.HeaderName].ToString().Should().Be(context.TraceIdentifier);
    }
}
