namespace EventFlow.Domain.Common;

/// <summary>
/// ISO 4217 currencies the platform knows, with their decimal places (PRD §10.7: never assume
/// all currencies use the same number of decimals). Which ones are *enabled* is configuration.
/// </summary>
public static class Currencies
{
    private static readonly Dictionary<string, int> MinorUnits = new(StringComparer.Ordinal)
    {
        ["NPR"] = 2, // Nepalese rupee (paisa)
        ["INR"] = 2,
        ["USD"] = 2,
        ["EUR"] = 2,
        ["GBP"] = 2,
        ["AUD"] = 2,
        ["JPY"] = 0,
        ["KWD"] = 3,
    };

    public static bool IsKnown(string? code) => code is not null && MinorUnits.ContainsKey(code);

    /// <summary>Number of decimal places for the currency, e.g. 2 for NPR, 0 for JPY.</summary>
    public static int DecimalsOf(string code) => MinorUnits[code];

    /// <summary>
    /// Rounds to the currency's smallest unit, halves away from zero (commercial rounding:
    /// NPR 10.125 → 10.13), so every computed amount can actually be charged.
    /// </summary>
    public static decimal Round(decimal amount, string code) =>
        decimal.Round(amount, DecimalsOf(code), MidpointRounding.AwayFromZero);

    /// <summary>
    /// Rounds down to the currency's smallest unit (NPR 333.339 → 333.33), for amounts the platform
    /// pays out under a percentage rule, so it never gives back more than the rule allows.
    /// </summary>
    public static decimal RoundDown(decimal amount, string code)
    {
        var factor = (decimal)Math.Pow(10, DecimalsOf(code));
        return decimal.Floor(amount * factor) / factor;
    }

    /// <summary>True when <paramref name="amount"/> has no more decimals than the currency allows.</summary>
    public static bool FitsMinorUnits(decimal amount, string code) => decimal.Round(amount, DecimalsOf(code)) == amount;
}
