using EventFlow.Infrastructure.Identity.Tokens;

namespace EventFlow.UnitTests.TestDoubles;

public static class TestJwt
{
    /// <summary>Fixed 48-byte test key (base64). Test-only; never used outside unit tests.</summary>
    public const string SigningKey = "dGVzdC1zaWduaW5nLWtleS1mb3ItdW5pdC10ZXN0cy1vbmx5LTQ4LWJ5dGVzISE=";

    public static JwtOptions Options(Action<JwtOptions>? configure = null)
    {
        var options = new JwtOptions { SigningKey = SigningKey };
        configure?.Invoke(options);
        return options;
    }
}
