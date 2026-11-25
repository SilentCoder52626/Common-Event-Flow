using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EventFlow.Domain.Common;

/// <summary>
/// URL-safe identifiers such as <c>arts-culture</c>: lowercase ASCII letters, digits and single
/// hyphens. Used for category and event URLs.
/// </summary>
public static partial class Slug
{
    /// <summary>
    /// Derives a slug from free text: accents are removed ("Café" → "cafe"), anything else that is
    /// not a letter or digit becomes a hyphen. Returns an empty string when nothing usable remains
    /// (e.g. text written only in a non-Latin script); callers must then ask for a slug.
    /// </summary>
    public static string From(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var lastWasHyphen = true; // suppresses a leading hyphen
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue; // drop accents left over after decomposition
            }

            var lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(lower);
                lastWasHyphen = false;
            }
            else if (!lastWasHyphen)
            {
                builder.Append('-');
                lastWasHyphen = true;
            }
        }

        var slug = builder.ToString().TrimEnd('-');
        if (slug.Length > maxLength)
        {
            slug = slug[..maxLength].TrimEnd('-');
        }
        return slug;
    }

    /// <summary>True for a well-formed slug such as <c>music-2026</c>.</summary>
    public static bool IsValid(string? value, int maxLength) =>
        !string.IsNullOrEmpty(value) && value.Length <= maxLength && Pattern().IsMatch(value);

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex Pattern();
}
