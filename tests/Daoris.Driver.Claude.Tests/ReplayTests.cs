using System.Text;
using Daoris.Runtime;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;

namespace Daoris.Driver.Claude.Tests;

public sealed class ReplayTests
{
    static async Task<Replay> Play(Recording tape, params string[] lines)
    {
        var machine = new Replay(tape);
        var ct = Patience.Token;
        var program = await machine.StartAsync("claude", ["--resume", Session], "/work", new Dictionary<string, string>(), ct);
        using var streams = program.Value!.Streams!;
        await streams.Input.WriteAsync(Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"), ct);
        streams.Input.Dispose();
        await machine.EndedAsync(program.Value.Tree, ct);
        return machine;
    }

    const string Session = "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa";

    [Fact]
    public async Task An_explicit_exit_checks_extra_buffered_input()
    {
        const string last = """{"type":"last"}""";
        var machine = await Play(Tape(In(last), Exit(17)), last, "unexpected");
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => machine.Live());
    }
}
