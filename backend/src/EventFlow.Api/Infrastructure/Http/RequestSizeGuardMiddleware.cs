using System.Globalization;
using EventFlow.Api.Infrastructure.Errors;
using EventFlow.Domain.Common.Errors;
using Microsoft.AspNetCore.Http.Metadata;

namespace EventFlow.Api.Infrastructure.Http;

/// <summary>
/// Answers oversized requests with a clear 413 PAYLOAD_TOO_LARGE before reading the body, using the
/// endpoint's declared size limit. (Without this, the server still enforces the limit, but the
/// client only learns that the form data could not be read.)
/// </summary>
public sealed class RequestSizeGuardMiddleware
{
    private readonly RequestDelegate _next;

    public RequestSizeGuardMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
        if (limit is { } max && context.Request.ContentLength is { } length && length > max)
        {
            var megabytes = (max / (1024d * 1024d)).ToString("0.#", CultureInfo.InvariantCulture);
            var problem = ApiProblems.Create(
                context,
                StatusCodes.Status413PayloadTooLarge,
                ErrorCodes.PayloadTooLarge,
                $"The upload is too large. The limit is about {megabytes} MB.");
            await ApiProblems.WriteAsync(context, problem, context.RequestAborted);
            return;
        }

        await _next(context);
    }
}
