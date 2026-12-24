using System.Text;

namespace Daoris.Hal.Windows.Tests;

/// <summary>Stands in a distribution beside the programs of a case and holds each by a descriptor of the process itself (pidfd). Linux tells their end
/// through it, so nobody looks again and again, and an id used again is not taken for the one that had it. One start serves a whole case.
///
/// A program says its own name and id: `own` leads a session of its own, `bare` and `below` carry no mark of Daoris, any other carries it. The witness
/// refuses one that is not so, since the case would then prove nothing. What it still holds as it is let go is ended, so a failed case leaves nothing.</summary>
sealed class WslWitness : IAsyncDisposable
{
    const string Script = """
        import os, select, signal, sys
        here, ours, held, ends = os.getcwd(), (os.getpid(), os.getppid()), {}, select.poll()
        ends.register(0, select.POLLIN)

        def hold(pid, name):
            try:
                fd = os.pidfd_open(pid)
            except ProcessLookupError:
                return False
            try:
                if os.readlink(f'/proc/{pid}/cwd') == here:
                    held[fd] = (pid, name)
                    ends.register(fd, select.POLLIN)
                    return True
            except OSError:
                pass
            os.close(fd)
            return False

        def take(wait):
            asked = False
            for fd, _ in ends.poll(wait):
                if fd == 0:
                    asked = True
                else:
                    ends.unregister(fd)
                    os.close(fd)
                    del held[fd]
            return asked

        for given in sys.argv[1:]:
            name, pid = given.split()
            pid = int(pid)
            if not hold(pid, name):
                sys.exit(f'{given} does not run in {here}')
            with open(f'/proc/{pid}/environ', 'rb') as environ:
                if (b'DAORIS_TREE=' in environ.read()) == (name in ('bare', 'below')) or name == 'own' and os.getsid(pid) != pid:
                    sys.exit(f'{given} is not what its name says')
        print('holding', flush=True)

        while ask := os.read(0, 1):
            if ask == b'r':
                take(0)
                print(*sorted(name for _, name in held.values()), flush=True)
                continue
            while True:
                known = {pid for pid, _ in held.values()}
                for pid in map(int, filter(str.isdigit, os.listdir('/proc'))):
                    if pid not in known and pid not in ours:
                        hold(pid, 'unnamed')
                if not held:
                    print('gone', flush=True)
                    break
                if take(None):
                    break
        for fd in held:
            try:
                signal.pidfd_send_signal(fd, signal.SIGKILL)
            except ProcessLookupError:
                pass
        """;

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);
    readonly ITree tree;
    readonly StreamReader told;
    readonly Task<string> error;

    WslWitness(ITree tree) => (this.tree, told, error) = (tree, new(tree.Output), new StreamReader(tree.Error).ReadToEndAsync());

    /// <param name="programs">Each as its name and its id, as the program said them.</param>
    public static async Task<WslWitness> Of(IProcesses processes, string site, SiteReading reading, string folder, IEnumerable<string> programs)
    {
        var started = processes.Start(new("python3", ["-c", Script.ReplaceLineEndings("\n"), .. programs], reading.Environment, FilePath.Parse(folder)) { Site = site });
        var witness = new WslWitness(started is StartResult.Started { Tree: var tree } ? tree : throw new InvalidOperationException(((StartResult.NotStarted)started).Detail));
        try
        {
            await witness.HearAsync();
            return witness;
        }
        catch
        {
            await witness.DisposeAsync();
            throw;
        }
    }

    /// <summary>The names of those that run at this moment.</summary>
    public Task<string> RunningAsync() => AskAsync("r");

    /// <summary>Completes as the last of them has ended, and with them whoever else works in the folder: the shell above a program is one.</summary>
    public Task GoneAsync() => AskAsync("g");

    async Task<string> AskAsync(string question)
    {
        await tree.Input.WriteAsync(Encoding.ASCII.GetBytes(question));
        await tree.Input.FlushAsync();
        return await HearAsync();
    }

    async Task<string> HearAsync() =>
        await told.ReadLineAsync().WaitAsync(Bound) ?? throw new InvalidOperationException($"the witness ended: {await error.WaitAsync(Bound)}");

    public async ValueTask DisposeAsync()
    {
        await using var _ = tree;
        await tree.Input.DisposeAsync();   // it ends what it still holds, then itself
        await tree.Exited.WaitAsync(Bound);
    }
}
