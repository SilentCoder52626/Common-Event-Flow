using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>Real ticket issuing with a fixed test key.</summary>
public static class TestTickets
{
    /// <summary>32 bytes, base64. Test only.</summary>
    public const string Key = "dGVzdC10aWNrZXQta2V5LTMyLWJ5dGVzLWxvbmctLS0=";

    public static TicketTokens Tokens() => new(Options.Create(new TicketOptions { TokenKey = Key }));

    public static TicketIssuer Issuer(AppDbContext db) => new(db, Tokens());
}
