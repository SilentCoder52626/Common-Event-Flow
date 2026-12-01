using System.Net;
using System.Text;
using EventFlow.Application.Common.Email;

namespace EventFlow.Infrastructure.Notifications;

/// <summary>A button in an email: one clear thing to do.</summary>
public sealed record EmailAction(string Label, string Url);

/// <summary>A labelled fact, shown as a row: "Booking number: EF-7K3M-9QX2".</summary>
public sealed record EmailDetail(string Label, string Value);

/// <summary>An image shown in the email (a ticket's QR code), with its alt text and a caption under it.</summary>
public sealed record EmailImage(EmailInlineImage Image, string AltText, string Caption);

/// <summary>What an email says, independent of how it is laid out.</summary>
public sealed record EmailContent(
    string Subject,
    IReadOnlyList<string> Paragraphs,
    EmailAction? Action = null,
    IReadOnlyList<EmailDetail>? Details = null,
    string? Footnote = null,
    IReadOnlyList<EmailImage>? Images = null);

/// <summary>
/// The one layout every platform email uses: plain text (for simple clients and spam filters) and
/// HTML with inline styles (email clients ignore style sheets). Every value is HTML-encoded, so a
/// name or event title such as "&lt;a href=…&gt;" cannot inject markup or links.
/// </summary>
public static class EmailLayout
{
    public static EmailMessage Render(string toAddress, string? toName, EmailContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hello," : $"Hello {toName},";
        var details = content.Details ?? [];

        var text = new StringBuilder().Append(greeting).Append("\n\n");
        foreach (var p in content.Paragraphs)
        {
            text.Append(p).Append("\n\n");
        }
        foreach (var d in details)
        {
            text.Append(d.Label).Append(": ").Append(d.Value).Append('\n');
        }
        if (details.Count > 0)
        {
            text.Append('\n');
        }
        foreach (var image in content.Images ?? [])
        {
            text.Append(image.Caption).Append('\n');
        }
        if (content.Images is { Count: > 0 })
        {
            text.Append('\n');
        }
        if (content.Action is { } action)
        {
            text.Append(action.Label).Append(": ").Append(action.Url).Append("\n\n");
        }
        if (content.Footnote is { } note)
        {
            text.Append(note).Append("\n\n");
        }
        text.Append("— CommonEventFlow\n");

        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"en\">\n")
            .Append("<body style=\"margin:0;padding:24px;background:#f6f7f9;font-family:Arial,Helvetica,sans-serif;color:#1d2433\">\n")
            .Append("  <table role=\"presentation\" width=\"100%\" style=\"max-width:560px;margin:0 auto;background:#ffffff;border-radius:10px;padding:32px\">\n")
            .Append("    <tr><td>\n")
            .Append("      <p style=\"font-size:16px;margin:0 0 16px\">").Append(Encode(greeting)).Append("</p>\n");
        foreach (var p in content.Paragraphs)
        {
            html.Append("      <p style=\"font-size:16px;line-height:1.5;margin:0 0 16px\">").Append(Encode(p)).Append("</p>\n");
        }
        if (details.Count > 0)
        {
            html.Append("      <table role=\"presentation\" style=\"border-collapse:collapse;margin:8px 0 24px;font-size:15px\">\n");
            foreach (var d in details)
            {
                html.Append("        <tr><td style=\"padding:4px 16px 4px 0;color:#5b6475;vertical-align:top\">").Append(Encode(d.Label))
                    .Append("</td><td style=\"padding:4px 0;font-weight:bold\">").Append(Encode(d.Value)).Append("</td></tr>\n");
            }
            html.Append("      </table>\n");
        }
        foreach (var image in content.Images ?? [])
        {
            html.Append("      <p style=\"text-align:center;margin:8px 0 24px\"><img src=\"cid:").Append(Encode(image.Image.ContentId))
                .Append("\" alt=\"").Append(Encode(image.AltText))
                .Append("\" width=\"220\" height=\"220\" style=\"display:block;margin:0 auto 8px;background:#ffffff\"><span style=\"font-size:18px;font-weight:bold;letter-spacing:1px\">")
                .Append(Encode(image.Caption)).Append("</span></p>\n");
        }
        if (content.Action is { } button)
        {
            html.Append("      <p style=\"margin:8px 0 24px\">\n")
                .Append("        <a href=\"").Append(Encode(button.Url))
                .Append("\" style=\"display:inline-block;background:#1f5fbf;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-weight:bold\">")
                .Append(Encode(button.Label)).Append("</a>\n")
                .Append("      </p>\n")
                .Append("      <p style=\"font-size:13px;line-height:1.5;color:#5b6475;margin:0 0 8px\">If the button does not work, copy this link into your browser:<br><span style=\"word-break:break-all\">")
                .Append(Encode(button.Url)).Append("</span></p>\n");
        }
        if (content.Footnote is { } footnote)
        {
            html.Append("      <p style=\"font-size:13px;line-height:1.5;color:#5b6475;margin:16px 0 0\">").Append(Encode(footnote)).Append("</p>\n");
        }
        html.Append("    </td></tr>\n  </table>\n</body>\n</html>\n");

        var inline = content.Images is { Count: > 0 } images ? images.Select(i => i.Image).ToList() : null;
        return new EmailMessage(toAddress, toName, content.Subject, text.ToString(), html.ToString(), inline);
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
