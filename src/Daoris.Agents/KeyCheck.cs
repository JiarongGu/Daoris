using System.Net;
using System.Net.Http.Headers;

namespace Daoris.Agents;

/// <summary>Whether an OpenAI-compatible endpoint accepts a key, by a read that spends nothing: `GET {base}/models` with the key as a bearer token.
/// 200 is accepted, 401 and 403 are refused, and anything else, or no answer in time, is no reading (null).</summary>
internal static class KeyCheck
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    public static async Task<bool?> AcceptedAsync(ApiEndpoint endpoint, CancellationToken ct)
    {
        using var client = new HttpClient { Timeout = Patience };
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.BaseUrl.TrimEnd('/') + "/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Key);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => true,
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => false,
                _ => null,
            };
        }
        catch (Exception e) when ((e is HttpRequestException or TaskCanceledException or InvalidOperationException) && !ct.IsCancellationRequested) { return null; }
    }
}
