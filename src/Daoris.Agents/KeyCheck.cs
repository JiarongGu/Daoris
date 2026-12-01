using System.Net;
using System.Net.Http.Headers;

namespace Daoris.Agents;

/// <summary>Whether an OpenAI-compatible endpoint accepts a key, by a read that spends nothing: `GET {base}/models` with the key as a bearer token.
/// 200 is accepted, 401 is refused, and anything else (403 and a redirect included, which is never followed, so the key goes nowhere but the
/// endpoint), or no answer in time, is no reading (null).</summary>
internal static class KeyCheck
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Patience };

    public static async Task<bool?> AcceptedAsync(ApiEndpoint endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.BaseUrl.TrimEnd('/') + "/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Key);
        try
        {
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => true,
                HttpStatusCode.Unauthorized => false,
                _ => null,
            };
        }
        catch (Exception e) when ((e is HttpRequestException or TaskCanceledException or InvalidOperationException) && !ct.IsCancellationRequested) { return null; }
    }
}
