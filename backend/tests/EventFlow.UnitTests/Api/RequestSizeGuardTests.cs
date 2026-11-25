using System.Text.Json;
using EventFlow.Api.Infrastructure.Http;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EventFlow.UnitTests.Api;

public class RequestSizeGuardTests
{
    private static DefaultHttpContext Request(long? contentLength, long? limit)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "t-413" };
        context.Request.ContentLength = contentLength;
        context.Response.Body = new MemoryStream();
        var metadata = limit is null ? new EndpointMetadataCollection() : new EndpointMetadataCollection(new RequestSizeLimitAttribute(limit.Value));
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "upload"));
        return context;
    }

    private static async Task<bool> PassesAsync(DefaultHttpContext context)
    {
        var passed = false;
        await new RequestSizeGuardMiddleware(_ => { passed = true; return Task.CompletedTask; }).InvokeAsync(context);
        return passed;
    }

    [Fact]
    public async Task Oversized_requests_get_a_clear_413_without_reaching_the_endpoint()
    {
        var context = Request(contentLength: 6 * 1024 * 1024, limit: 5 * 1024 * 1024);

        (await PassesAsync(context)).Should().BeFalse();

        context.Response.StatusCode.Should().Be(413);
        context.Response.Body.Position = 0;
        var body = JsonDocument.Parse(context.Response.Body).RootElement;
        body.GetProperty("code").GetString().Should().Be(ErrorCodes.PayloadTooLarge);
        body.GetProperty("detail").GetString().Should().Contain("5 MB");
    }

    [Theory]
    [InlineData(1024L, 5L * 1024 * 1024)]      // within the limit
    [InlineData(null, 5L * 1024 * 1024)]       // no Content-Length: the server's hard limit still applies
    [InlineData(999_999_999L, null)]           // endpoint without a declared limit
    public async Task Other_requests_pass_through(long? contentLength, long? limit)
        => (await PassesAsync(Request(contentLength, limit))).Should().BeTrue();
}
