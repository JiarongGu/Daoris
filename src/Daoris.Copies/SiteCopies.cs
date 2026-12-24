using Daoris.Hal.Protocol;

namespace Daoris.Copies;

/// <summary>Place checkouts of a site's own repositories with them. Keep whichever name of the site the
/// resolved repository uses, so a relative link from the checkout works on both systems.</summary>
public static class SiteCopies
{
    const string Suffix = "/.daoris/copies";

    internal static async Task<(string Home, string Project)> FolderAsync(HalClient hal, string id, string folder, DateTimeOffset by, CancellationToken ct)
    {
        var site = (await hal.EnvironmentAsync(by, ct, id)).OrThrow()?.Site
            ?? throw new IOException($"No home for site {id}");
        var home = site.Home.TrimEnd('/') + Suffix;
        var root = site.Roots.FirstOrDefault(r => r.Site == "" &&
            folder.StartsWith(r.Host + "/", StringComparison.OrdinalIgnoreCase));
        return (root is null ? site.ToHost(home) : root.Host + home,
            site.ToSite(folder) ?? throw new IOException($"{site.Called} does not reach '{folder}'"));
    }

    public static async Task<string?> ManagedAsync(Func<string, string?> nativeSite, HalClient hal, string folder, DateTimeOffset by, CancellationToken ct) =>
        folder.Contains(Suffix, StringComparison.OrdinalIgnoreCase) && nativeSite(folder) is { } site
            ? (await FolderAsync(hal, site, folder, by, ct)).Home : null;
}
