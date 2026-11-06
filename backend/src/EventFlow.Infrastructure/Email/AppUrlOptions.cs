using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Email;

/// <summary>Public URLs used in emails, bound from the <c>App</c> configuration section.</summary>
public sealed class AppUrlOptions
{
    public const string SectionName = "App";

    /// <summary>Base URL of the web app, e.g. https://events.example.com. Links in emails point here.</summary>
    public string WebBaseUrl { get; set; } = string.Empty;
}

public sealed class AppUrlOptionsValidator : IValidateOptions<AppUrlOptions>
{
    public ValidateOptionsResult Validate(string? name, AppUrlOptions options) =>
        Uri.TryCreate(options.WebBaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("App:WebBaseUrl must be an absolute http(s) URL.");
}
