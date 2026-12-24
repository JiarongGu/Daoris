using System.IO.Pipes;
using System.Text.RegularExpressions;
using Daoris.Runtime;

namespace Daoris.Driver;

public static class SignIn
{
    const string Relay = "DAORIS_SIGNIN_PIPE";

    // A program that honors BROWSER invokes the same installed host, inside the login's process group.
    // Hand the link to the pending attempt before any normal startup, without a file or a second browser.
    public static int? Enter(string[] args, string host)
    {
        if (Environment.GetEnvironmentVariable(Relay) is not { Length: > 0 } name)
        {
            AppContext.SetData(Relay, host);
            return null;
        }
        if (args is not [var link] || !Uri.TryCreate(link, UriKind.Absolute, out var url) || url.Scheme != "https") return 1;
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
            pipe.Connect(5000);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(link);
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException) { return 1; }
    }

    public static async Task ViaLink(AccountProcess process, string[] command, Action<SignInPrompt> show, CancellationToken ct, bool browser = false, bool paste = false)
    {
        if (!browser || process.LocalVariables is not { } variables || AppContext.GetData(Relay) is not string host || !File.Exists(host))
        {
            await Run(process, command, show, paste, ct).ConfigureAwait(false);
            return;
        }

        var name = $"daoris-signin-{Guid.NewGuid():N}";
        using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        async Task Receive()
        {
            await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
            using var reader = new StreamReader(pipe);
            if (await reader.ReadLineAsync(stop.Token).ConfigureAwait(false) is { Length: > 0 } link) show(new(link) { Pastes = paste });
        }

        var receive = Receive();
        variables[Relay] = name;
        variables["BROWSER"] = host;
        try { await Run(process, command, null, paste, ct).ConfigureAwait(false); }
        finally
        {
            variables.Remove(Relay);
            variables.Remove("BROWSER");
            stop.Cancel();
            try { await receive.ConfigureAwait(false); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
    }

    static Task Run(AccountProcess process, string[] command, Action<SignInPrompt>? show, bool paste, CancellationToken ct) =>
        process.RunAsync(command, async (streams, exit, until) =>
        {
            async Task Follow(Stream stream)
            {
                if (show is null)
                {
                    await stream.CopyToAsync(Stream.Null, until).ConfigureAwait(false);
                    return;
                }
                using var reader = new StreamReader(stream, leaveOpen: true);
                while (await reader.ReadLineAsync(until).ConfigureAwait(false) is { } line)
                {
                    var link = Regex.Match(line, @"https://[^\s\x1b]+");
                    if (link.Success) show(new(link.Value) { Pastes = paste });
                }
            }
            async Task HandOver(CancellationToken stop)
            {
                while (true)
                {
                    var code = await process.PastedAsync(stop).ConfigureAwait(false);
                    await streams.Input.WriteAsync(System.Text.Encoding.UTF8.GetBytes(code + "\n"), stop).ConfigureAwait(false);
                    await streams.Input.FlushAsync(stop).ConfigureAwait(false);
                }
            }

            var output = Task.WhenAll(Follow(streams.Output), Follow(streams.Error));
            if (paste)
            {
                using var done = CancellationTokenSource.CreateLinkedTokenSource(until);
                var input = HandOver(done.Token);
                await Task.WhenAny(output, input).ConfigureAwait(false);
                done.Cancel();
                try { await input.ConfigureAwait(false); }
                catch (OperationCanceledException) when (done.IsCancellationRequested) { }
            }
            await output.ConfigureAwait(false);
            if (await exit().ConfigureAwait(false) != 0) throw new IOException();
            process.Authenticated();
            return true;
        }, ct);
}
