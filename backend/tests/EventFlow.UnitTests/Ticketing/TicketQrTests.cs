using EventFlow.Infrastructure.Ticketing;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Ticketing;

/// <summary>What a ticket's QR code carries, and that it scans (Phase 7.2).</summary>
public sealed class TicketQrTests
{
    private static readonly string Token = TestTickets.Tokens().TokenFor(Guid.Parse("4f0c1e2d-5b6a-4c7d-8e9f-0a1b2c3d4e5f"), 1);

    [Fact]
    public void The_code_carries_only_a_prefix_and_the_token_and_scans_back_to_it()
    {
        var payload = TicketQr.Payload(Token);

        var (text, width, height) = QrReader.Read(TicketQr.Png(payload));

        payload.Should().Be($"EFT1.{Token}").And.HaveLength(48);
        text.Should().Be(payload);
        width.Should().Be(height).And.BeInRange(250, 600, "big enough for a phone to scan at arm's length, small to send");
    }

    [Fact]
    public void A_scanned_ticket_code_gives_back_its_token()
    {
        TicketQr.TryReadToken($"EFT1.{Token}", out var token).Should().BeTrue();
        token.Should().Be(Token);
        TicketQr.TryReadToken($"  EFT1.{Token}\n", out _).Should().BeTrue("scanners may add whitespace");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com/")]
    [InlineData("EFT2.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("EFT1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 42 characters
    [InlineData("EFT1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // not Base64url
    [InlineData("EFT1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'--")]
    public void Anything_else_is_not_a_ticket(string? scanned) =>
        TicketQr.TryReadToken(scanned, out _).Should().BeFalse();
}
