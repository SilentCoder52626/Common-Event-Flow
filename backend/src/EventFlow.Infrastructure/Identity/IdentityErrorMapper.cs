using Microsoft.AspNetCore.Identity;

namespace EventFlow.Infrastructure.Identity;

/// <summary>Maps ASP.NET Identity errors to request fields so the UI can show them inline.</summary>
public static class IdentityErrorMapper
{
    public const string PasswordField = "password";
    public const string EmailField = "email";
    public const string GeneralField = "general";

    public static Dictionary<string, string[]> ToFieldErrors(IEnumerable<IdentityError> errors) => errors
        .GroupBy(e => FieldFor(e.Code))
        .ToDictionary(g => g.Key, g => g.Select(e => e.Description).Distinct().ToArray());

    public static string FieldFor(string code) => code switch
    {
        _ when code.StartsWith("Password", StringComparison.Ordinal) => PasswordField,
        _ when code.Contains("Email", StringComparison.Ordinal) => EmailField,
        _ when code.Contains("UserName", StringComparison.Ordinal) => EmailField, // user name is the email
        _ => GeneralField,
    };

    public static bool IsDuplicateAccount(IEnumerable<IdentityError> errors) => errors.Any(e =>
        e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName));
}
