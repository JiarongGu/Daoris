using System.Text;
using Daoris.Runtime;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;

namespace Daoris.Driver.Claude.Tests;

public sealed class ReplayTests
{
    static Task<Replay> Play(Recording tape, params string[] lines) => Play(tape, string.Join('\n', lines) + "\n", true);

    static async Task<Replay> Play(Recording tape, string input, bool close)
    {
        var machine = new Replay(tape);
        var ct = Patience.Token;
        var program = await machine.StartAsync("claude", ["--resume", Session], "/work", new Dictionary<string, string>(), ct);
        using var streams = program.Value!.Streams!;
        await streams.Input.WriteAsync(Encoding.UTF8.GetBytes(input), ct);
        if (close) streams.Input.Dispose();
        await machine.EndedAsync(program.Value.Tree, ct);
        return machine;
    }

    const string Session = "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa";

    [Theory]
    [InlineData("unexpected\n")]
    [InlineData("unfinished")]
    public async Task An_explicit_exit_checks_extra_buffered_input(string extra)
    {
        const string last = """{"type":"last"}""";
        var machine = await Play(Tape(In(last), Exit(17)), last + "\n" + extra, false);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => machine.Live());
    }

    [Fact]
    public async Task One_placeholder_can_be_a_prefix_of_another()
    {
        var machine = await Play(Tape(User(), User(turn: 10)),
            Codec.User(Session, Guid.NewGuid().ToString(), "go"), Codec.User(Session, Guid.NewGuid().ToString(), "go"));
        Assert.False(machine.Live());
    }

    [Theory]
    [InlineData("$recorded")]
    [InlineData("bbbbbbbb-bbbb-4bbb-bbbb-bbbbbbbbbbbb")]
    public async Task The_capture_supplies_its_session_key_and_observations(string key)
    {
        var observed = new ActId(4, 8, "a");
        var machine = await Play(Tape(In(User().Wire.Replace("$session", key))) with
        {
            Arguments = ["--session-id", key], Effects = [new(1, observed)]
        }, Codec.User(Session, Guid.NewGuid().ToString(), "go"));
        Assert.False(machine.Live());
        Assert.Equal(observed, Assert.Single(machine.Effects));
    }
}
