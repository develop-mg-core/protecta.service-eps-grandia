using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace SendEpsGrandia.Helpers;

public readonly record struct HttpCallResult(
    bool IsSuccess,
    HttpStatusCode StatusCode,
    string Content,
    string ReasonPhrase = "");

public static class HttpClientHelper
{
    private static readonly HttpClient _httpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        MaxConnectionsPerServer = 50
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public static Task<HttpCallResult> PostJsonAsync(
        string url,
        string jsonBody,
        string bearerToken = null,
        int timeoutSeconds = 30,
        CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, url, jsonBody, bearerToken, timeoutSeconds, cancellationToken);

    public static Task<HttpCallResult> GetAsync(
        string url,
        string bearerToken = null,
        int timeoutSeconds = 30,
        CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Get, url, null, bearerToken, timeoutSeconds, cancellationToken);

    private static async Task<HttpCallResult> SendAsync(
        HttpMethod method,
        string url,
        string jsonBody,
        string bearerToken,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds > 0 ? timeoutSeconds : 30));

        using var request = new HttpRequestMessage(method, url);

        if (jsonBody is not null)
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        if (!string.IsNullOrWhiteSpace(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

        using var response = await _httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
        string content = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);

        return new HttpCallResult(
            response.IsSuccessStatusCode,
            response.StatusCode,
            content,
            response.ReasonPhrase ?? string.Empty);
    }
}