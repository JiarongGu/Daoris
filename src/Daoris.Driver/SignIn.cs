using System.Text.RegularExpressions;
using Daoris.Runtime;

namespace Daoris.Driver;

public static class SignIn
{
    public static Task ViaLink(AccountProcess process, string[] command, Action<SignInPrompt> show, CancellationToken ct) =>
        process.RunAsync(command, async (streams, exit, until) =>
        {
            async Task Follow(Stream stream)
            {
                using var reader = new StreamReader(stream, leaveOpen: true);
                while (await reader.ReadLineAsync(until).ConfigureAwait(false) is { } line)
                {
                    var link = Regex.Match(line, @"https://[^\s\x1b]+");
                    if (link.Success) show(new(link.Value));
                }
            }
            await Task.WhenAll(Follow(streams.Output), Follow(streams.Error)).ConfigureAwait(false);
            if (await exit().ConfigureAwait(false) != 0) throw new IOException();
            process.Authenticated();
            return true;
        }, ct);
}
