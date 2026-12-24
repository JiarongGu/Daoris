using System.Web;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>The end of a sign-in on a web page, where the provider's program runs at a site. The page sends the browser to an address of this computer
/// that the program listens on, by its own choice of port. The browser of the system Daoris runs on mostly reaches it. Where it does not, the page it
/// cannot open still shows the address, and the person hands that over: it is asked for once more from inside the site.</summary>
public static class SignInReturn
{
    /// <summary>The address on this computer the page is told to come back to, none where it ends elsewhere.</summary>
    public static Uri? Of(string link) => Uri.TryCreate(link, UriKind.Absolute, out var page) && Query(page)["redirect_uri"] is { } back
        && Uri.TryCreate(back, UriKind.Absolute, out var address) && address is { IsLoopback: true, Scheme: "http" } ? address : null;

    /// <summary>The address handed over, where it is the end of this sign-in and of no other. Anything else is never asked for.</summary>
    public static Uri? Accept(string link, string given)
    {
        if (Of(link) is not { } back || !Uri.TryCreate(given.Trim(), UriKind.Absolute, out var address)) return null;
        var (asked, said) = (Query(new Uri(link)), Query(address));
        return address.IsLoopback && address.Scheme == back.Scheme && address.Port == back.Port && address.AbsolutePath == back.AbsolutePath
            && address.UserInfo.Length == 0 && said["state"] == asked["state"] && (said["code"] ?? said["error"]) is { Length: > 0 } ? address : null;
    }

    static System.Collections.Specialized.NameValueCollection Query(Uri address) => HttpUtility.ParseQueryString(address.Query);

    internal static async Task<bool> SendAsync(AccountAttempt process, Uri address, CancellationToken ct) =>
        process.Site?.LoopbackGet is { Length: > 0 } command && await process.RunAsync(command, async (streams, exit, until) =>
        {
            await streams.Input.WriteAsync(System.Text.Encoding.UTF8.GetBytes(address.AbsoluteUri + "\n"), until).ConfigureAwait(false);
            await streams.Input.DisposeAsync().ConfigureAwait(false);
            await Task.WhenAll(streams.Output.CopyToAsync(Stream.Null, until), streams.Error.CopyToAsync(Stream.Null, until)).ConfigureAwait(false);
            return await exit().ConfigureAwait(false) == 0;
        }, ct).ConfigureAwait(false);
}
