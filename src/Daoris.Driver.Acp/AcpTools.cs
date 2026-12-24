using System.Collections;
using System.IO.Pipes;

namespace Daoris.Driver.Acp;

/// <summary>The child an ACP program starts for Daoris's tools on this system: the program that uses this library, started again with <see cref="Verb"/>.
/// So it is there however that program was built or installed, and no `dotnet` has to be found.</summary>
public static class AcpTools
{
    internal const string Verb = "daoris-acp-tools";
    static readonly TimeSpan Reach = TimeSpan.FromSeconds(10);

    // Where a runtime outside the usual place is, and which one is taken. The agent starts the child over its own environment, which need not say it.
    static readonly string[] Runtime = ["DOTNET_ROOT", "DOTNET_ROLL_FORWARD"];

    /// <summary>The first thing a program does with its arguments, before its own reading of them. The exit code to return at once where this start is
    /// the tools' child, none where it is the program's own.</summary>
    public static int? Enter(IReadOnlyList<string> arguments)
    {
        if (arguments is [Verb, var pipe]) return PassAsync(pipe).GetAwaiter().GetResult();
        // Kept for the process: a native plugin can bring this assembly too, and its copy has statics of its own.
        AppContext.SetData(Verb, true);
        return null;
    }

    /// <summary>How the agent starts the child for one pipe. A program that never entered would do its own work when started again, so it is refused.</summary>
    internal static (string Command, string[] Arguments, IReadOnlyDictionary<string, string> Variables) Child(string pipe)
    {
        if (AppContext.GetData(Verb) is not true)
            throw new InvalidOperationException($"An ACP agent gets its tools from this program started again, so its Main has to begin with {nameof(AcpTools)}.{nameof(Enter)}(args).");
        var file = Environment.ProcessPath ?? throw new InvalidOperationException("the system names no file for this program");
        string[] assembly = Path.GetFileNameWithoutExtension(file).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [Path.GetFullPath(Environment.GetCommandLineArgs()[0])] : [];
        return (file, [.. assembly, Verb, pipe], Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .Where(e => Runtime.Any(name => ((string)e.Key).StartsWith(name, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? ""));
    }

    // Only lines pass here. The doors and the session stay in the program that opened the pipe, and the child ends with whichever side ends first.
    static async Task<int> PassAsync(string name)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(Reach, CancellationToken.None).ConfigureAwait(false);
            var ended = await Task.WhenAny(Console.OpenStandardInput().CopyToAsync(pipe), pipe.CopyToAsync(Console.OpenStandardOutput())).ConfigureAwait(false);
            await ended.ConfigureAwait(false);
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync(e.Message).ConfigureAwait(false);
            return 1;
        }
    }
}
