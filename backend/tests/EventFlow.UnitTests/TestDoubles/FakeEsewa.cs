using System.Net;
using System.Text;
using System.Web;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// eSewa's transaction status check, answering in the shapes its documentation shows. Unknown
/// transactions are NOT_FOUND, as the UAT environment answers. Records every request.
/// </summary>
public sealed class FakeEsewa : HttpMessageHandler, IHttpClientFactory
{
    private readonly Dictionary<string, (string Status, string? RefId, string Amount)> _transactions = new(StringComparer.Ordinal);

    public List<Uri> Requests { get; } = [];

    /// <summary>Answer every request with this instead (e.g. 500, or eSewa's error body).</summary>
    public (HttpStatusCode Code, string Body)? Override { get; set; }

    public bool Unreachable { get; set; }

    /// <summary>Sets what the status check says about a transaction. Amount as eSewa writes it ("1000.0").</summary>
    public void Set(string transactionUuid, string status, string? refId = null, string amount = "1000.0") =>
        _transactions[transactionUuid] = (status, refId, amount);

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Requests.Add(request.RequestUri!);
        if (Unreachable)
        {
            throw new HttpRequestException("No route to eSewa.");
        }
        if (Override is { } o)
        {
            return Task.FromResult(Json(o.Code, o.Body));
        }

        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var uuid = query["transaction_uuid"] ?? string.Empty;
        var (status, refId, amount) = _transactions.TryGetValue(uuid, out var t) ? t : ("NOT_FOUND", null, query["total_amount"] ?? "0");
        var refJson = refId is null ? "null" : $"\"{refId}\"";
        return Task.FromResult(Json(HttpStatusCode.OK,
            $$"""{"product_code":"{{query["product_code"]}}","transaction_uuid":"{{uuid}}","total_amount":{{amount}},"status":"{{status}}","ref_id":{{refJson}}}"""));
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
