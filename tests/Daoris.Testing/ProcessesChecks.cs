using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The processes contract, written once: the stand-in's tests and each system's derive it. Every program here is the
/// behaviour stub (<see cref="Behaviour"/>), the same script language in memory and as a real program.</summary>
public abstract class ProcessesChecks
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);   // a hang fails here rather than holding the run

    /// <summary>The implementation under test, how a start names the stub, a folder that exists, and the least environment
    /// the stub needs to run on this system.</summary>
    protected abstract (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open();

    protected ITree Start(string script, params string[] more)
    {
        var (processes, stub, folder, environment) = Open();
        var started = processes.Start(new StartSpec(stub, [script, .. more], environment, folder));
        return Assert.IsType<StartResult.Started>(started).Tree;
    }

    static async Task<string?> Line(Stream stream)
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (await stream.ReadAsync(one).AsTask().WaitAsync(Bound) == 1)
        {
            if (one[0] == '\n') return Encoding.UTF8.GetString([.. bytes]).TrimEnd('\r');
            bytes.Add(one[0]);
        }
        return bytes.Count == 0 ? null : Encoding.UTF8.GetString([.. bytes]);
    }

    static async Task Send(Stream input, string text)
    {
        await input.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask().WaitAsync(Bound);
        await input.FlushAsync().WaitAsync(Bound);
    }

    [Fact]
    public async Task A_program_that_ends_by_itself_says_its_code()
    {
        await using var tree = Start("exit 7");
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task Output_arrives_as_it_comes_and_input_reaches_the_program_while_it_runs()
    {
        await using var tree = Start("print hello; readline; exit 0");
        Assert.Equal("hello", await Line(tree.Output));
        await Send(tree.Input, "back\n");
        Assert.Equal("back", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task Closing_the_input_ends_what_the_program_reads()
    {
        await using var tree = Start("echo; exit 3");
        await Send(tree.Input, "a\nb\n");
        tree.Input.Close();
        Assert.Equal(new string?[] { "a", "b" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        Assert.Null(await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 3), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task The_error_stream_is_apart_from_the_output()
    {
        await using var tree = Start("eprint oops; print fine; exit 0");
        Assert.Equal("fine", await Line(tree.Output));
        Assert.Equal("oops", await Line(tree.Error));
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task The_environment_is_exactly_the_one_given()
    {
        var (processes, stub, folder, environment) = Open();
        var given = new Dictionary<string, string>(environment) { ["DAORIS_PROBE"] = "yes" };
        var started = processes.Start(new StartSpec(stub, ["env DAORIS_PROBE; env DAORIS_NEVER_GIVEN; exit 0"], given, folder));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal(new string?[] { "yes", "<absent>" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task The_program_runs_in_the_folder_given()
    {
        var (_, _, folder, _) = Open();
        await using var tree = Start("cwd; exit 0");
        Assert.Equal(folder, FilePath.Parse((await Line(tree.Output))!));
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task Each_argument_reaches_the_program_unchanged()
    {
        string[] awkward = ["plain", "with space", "with \"quotes\"", @"trailing\", "", @"back\\slash \"" mix", "tab\there", "ünïcødé 漢字"];
        await using var tree = Start("args; exit 0", awkward);
        var heard = new List<string>();
        for (var i = 0; i < awkward.Length; i++) heard.Add(JsonSerializer.Deserialize<string>((await Line(tree.Output))!)!);
        Assert.Equal(awkward, heard);
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public void A_program_that_is_nowhere_or_a_folder_that_is_not_there_never_starts_and_says_why()
    {
        var (processes, stub, folder, environment) = Open();
        var nowhere = processes.Start(new StartSpec("daoris-no-such-program", [], environment, folder));
        var noFolder = processes.Start(new StartSpec(stub, ["exit 0"], environment, folder / "not-there"));
        Assert.Equal(StartFailure.NotFound, Assert.IsType<StartResult.NotStarted>(nowhere).Why);
        Assert.Equal(StartFailure.NoWorkingFolder, Assert.IsType<StartResult.NotStarted>(noFolder).Why);
    }

    [Fact]
    public async Task A_killed_program_ends_as_killed_and_its_output_ends()
    {
        await using var tree = Start("print up; hang");
        Assert.Equal("up", await Line(tree.Output));
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
        Assert.Null(await Line(tree.Output));
    }
}
