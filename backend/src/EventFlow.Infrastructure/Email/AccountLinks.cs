using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Email;

/// <summary>
/// Builds links to the web app's account pages. Identity tokens are base64url-encoded so they
/// survive URLs and email clients unchanged.
/// </summary>
public sealed class AccountLinks
{
    private readonly string _baseUrl;

    public AccountLinks(IOptions<AppUrlOptions> options) => _baseUrl = options.Value.WebBaseUrl.TrimEnd('/');

    public string VerifyEmail(Guid userId, string identityToken) =>
        $"{_baseUrl}/verify-email?userId={userId}&token={EncodeToken(identityToken)}";

    public string ResetPassword(Guid userId, string identityToken) =>
        $"{_baseUrl}/reset-password?userId={userId}&token={EncodeToken(identityToken)}";

    public string SignIn() => $"{_baseUrl}/login";

    public string ForgotPassword() => $"{_baseUrl}/forgot-password";

    public static string EncodeToken(string identityToken) =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(identityToken));

    /// <summary>Returns null if the value is not a validly encoded token.</summary>
    public static string? DecodeToken(string encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encoded));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
