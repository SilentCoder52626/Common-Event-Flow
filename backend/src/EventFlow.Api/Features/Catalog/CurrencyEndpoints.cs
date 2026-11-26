using EventFlow.Application.Inventory;
using EventFlow.Domain.Common;
using FastEndpoints;
using Microsoft.Extensions.Options;

namespace EventFlow.Api.Features.Catalog;

/// <summary>A currency prices can use, with its decimal places (NPR 2, JPY 0, KWD 3).</summary>
public sealed record CurrencyResponse(string Code, int Decimals)
{
    /// <summary>The enabled currencies the platform knows, in configured order.</summary>
    public static IReadOnlyList<CurrencyResponse> ListFrom(CurrencyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.EffectiveCurrencies()
            .Where(Currencies.IsKnown)
            .Select(code => new CurrencyResponse(code, Currencies.DecimalsOf(code)))
            .ToList();
    }
}

/// <summary>Public: which currencies ticket and slot prices may use.</summary>
public sealed class ListCurrenciesEndpoint : EndpointWithoutRequest<IReadOnlyList<CurrencyResponse>>
{
    private readonly IOptions<CurrencyOptions> _options;

    public ListCurrenciesEndpoint(IOptions<CurrencyOptions> options) => _options = options;

    public override void Configure()
    {
        Get("/currencies");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Catalog"));
        Summary(s =>
        {
            s.Summary = "List the currencies prices can use.";
            s.Description = "Enabled by configuration (NPR at launch). Prices may have at most 'decimals' decimal places.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(CurrencyResponse.ListFrom(_options.Value), ct);
}
