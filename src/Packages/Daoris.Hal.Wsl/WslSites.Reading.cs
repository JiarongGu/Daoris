namespace Daoris.Hal.Wsl;

public sealed partial class WslSites
{
    /// <summary>What <see cref="Probe"/> found, and the marks of what Daoris started there and still runs.</summary>
    /// <param name="Holds">Whether <see cref="Hold"/> can run there: an old or small `env` cannot give a program its signals back.</param>
    internal sealed record Reading(SiteReading Site, string[] Marks, bool Holds)
    {
        // What a program needs to find its owner's things and tools and to reach the network. The rest of a shell's environment is its own business.
        static readonly HashSet<string> Kept =
        [
            "HOME", "USER", "LOGNAME", "SHELL", "LANG", "LC_ALL", "LC_CTYPE", "TZ", "TMPDIR", "XDG_RUNTIME_DIR", "DBUS_SESSION_BUS_ADDRESS",
            "WSL_DISTRO_NAME", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "http_proxy", "https_proxy", "all_proxy", "no_proxy",
            "SSL_CERT_FILE", "SSL_CERT_DIR", "NODE_EXTRA_CA_CERTS", .. ToolVariables.Names,
        ];

        /// <summary>None where the shell never came to print its environment, or the environment names no home.</summary>
        public static Reading? Of(string output, string fence, string distribution, IReadOnlyList<MappedDrive> mapped)
        {
            if (output.Split(fence) is not [_, var shell, var rest, ..]) return null;
            var environment = new Dictionary<string, string>(StringComparer.Ordinal);
            string? search = null;
            foreach (var entry in shell.Trim('\n').Split('\0'))
                if (entry.IndexOf('=') is var at and > 0)
                {
                    if (entry[..at] == "PATH") search = entry[(at + 1)..];
                    else if (Kept.Contains(entry[..at])) environment[entry[..at]] = entry[(at + 1)..];
                }
            if (environment.GetValueOrDefault("HOME") is not { } home || !home.StartsWith('/') || search is null) return null;

            var lines = rest.Split('\n');
            string[] Each(string kind) => [.. lines.Where(line => line.StartsWith(kind + " ", StringComparison.Ordinal)).Select(line => line[(kind.Length + 1)..].Trim())];
            var mounts = new Mounts(Each("mount"), Each("told"));
            // Windows serves the distribution's own files under one of two server names, by its version. Both name the same files.
            string[] servers = [$"//wsl.localhost/{distribution}", $"//wsl$/{distribution}"];
            var named = Each("root").FirstOrDefault()?.Replace('\\', '/').TrimEnd('/');
            var root = servers.FirstOrDefault(server => string.Equals(server, named, StringComparison.OrdinalIgnoreCase)) ?? servers[0];
            // A program found in a folder of Windows, which WSL adds to the search path, is the Windows one, with the sign-in and the folders of
            // Windows, or a launcher for it that cannot run here.
            environment["PATH"] = string.Join(':', search.Split(':').Where(folder => folder.StartsWith('/') && !mounts.IsWindows(folder)));
            // A provider names its folders by where they really are, and compares them so.
            var real = Each("home").FirstOrDefault(folder => folder.StartsWith('/')) ?? home;
            return new(new(environment, real, [.. mounts.Roots.SelectMany(at => Names(at, mapped)), .. Own([root, .. servers.Where(server => server != root)], mapped)])
                { LoopbackGet = ["/bin/sh", "-c", WslSites.LoopbackGet] },
                [.. lines.Where(line => line.StartsWith(MarkName + "=", StringComparison.Ordinal)).Select(line => line[(MarkName.Length + 1)..].Trim()).Distinct()],
                lines.Contains("holds"));
        }

        /// <summary>Every name Windows has for a mounted folder: a letter for its share, then the name it was mounted by, then the share of a letter that
        /// was mounted. A person's folder is named by the letter where it has one, so that is the name a program's path is turned back to.</summary>
        static IEnumerable<SiteRoot> Names(SiteRoot at, IReadOnlyList<MappedDrive> mapped)
        {
            foreach (var (letter, share) in mapped)
                if (Below(share, at.Here) is { } further) yield return new(letter, at.There + Mounts.Linux(further));
                else if (Below(at.Here, share) is { } part) yield return new(letter + part, at.There);
            yield return at;
            foreach (var (letter, share) in mapped)
                if (Below(at.Here, letter) is { } part) yield return new(share + part, at.There);
        }

        /// <summary>The distribution's own files, by the names Windows serves them under and by each letter for a folder of them. The record names them by
        /// the server, so a letter comes after the server's name for the same folder.</summary>
        static IEnumerable<SiteRoot> Own(string[] servers, IReadOnlyList<MappedDrive> mapped) =>
        [
            .. servers.Select(server => new SiteRoot(server, "")),
            .. from drive in mapped
               let folder = servers.Select(server => Below(drive.Share, server)).FirstOrDefault(found => found is not null)
               where folder is not null
               from name in folder.Length == 0 ? [drive.Letter] : new[] { servers[0] + folder, drive.Letter }
               select new SiteRoot(name, Mounts.Linux(folder)),
        ];

        static string? Below(string path, string folder) => Mounts.Rest(path, folder, StringComparison.OrdinalIgnoreCase);
    }
}
