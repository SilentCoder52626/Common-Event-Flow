using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Email;

/// <summary>Public URLs used in emails and payment redirects, bound from the <c>App</c> configuration section.</summary>
public sealed class AppUrlOptions
{
    public const string SectionName = "App";

    /// <summary>Base URL of the web app, e.g. https://events.example.com. Links in emails point here.</summary>
    public string WebBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Public base URL of the API including its "/api" prefix, e.g. https://api.example.com/api, which
    /// payers' browsers reach when a payment provider sends them back. Empty: the web app serves the API
    /// under {WebBaseUrl}/api (the Vite dev proxy, or a reverse proxy in production).
    /// </summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>The API's public base URL, without a trailing slash.</summary>
    public string PublicApiBase() =>
        string.IsNullOrWhiteSpace(ApiBaseUrl) ? $"{WebBaseUrl.TrimEnd('/')}/api" : ApiBaseUrl.TrimEnd('/');
}

public sealed class AppUrlOptionsValidator : IValidateOptions<AppUrlOptions>
{
    public ValidateOptionsResult Validate(string? name, AppUrlOptions options)
    {
        if (!IsHttpUrl(options.WebBaseUrl))
        {
            return ValidateOptionsResult.Fail("App:WebBaseUrl must be an absolute http(s) URL.");
        }
        return string.IsNullOrWhiteSpace(options.ApiBaseUrl) || IsHttpUrl(options.ApiBaseUrl)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("App:ApiBaseUrl must be empty or an absolute http(s) URL.");
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
