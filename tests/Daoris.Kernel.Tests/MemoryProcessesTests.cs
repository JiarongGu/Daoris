namespace Daoris.Kernel.Tests;

// The process contract's fake side (design 52, D413): its programs are logics the in-memory host runs in this process over pipes, each named as the contract names it.
public sealed class MemoryProcessesTests : ProcessContract
{
    static readonly Dictionary<string, ProgramLogic> Programs = new()
    {
        ["says"] = io => { io.Out.Write(io.Arguments[0]); io.Error.Write(io.Arguments[1]); return int.Parse(io.Arguments[2]); },
        ["echoes"] = io => { io.Input.CopyTo(io.Output); return 0; },
        ["hexes"] = io => { var read = new byte[4096]; for (int n; (n = io.Input.Read(read)) > 0;) io.Out.WriteLine(Convert.ToHexStringLower(read, 0, n)); return 0; },
        ["prints"] = io => { io.Out.WriteLine(string.Join('|', io.Arguments.Select(name => io.Variable(name) ?? "undefined"))); return 0; },
        ["where"] = io => { io.Out.WriteLine(io.Folder); return 0; },
        ["parent"] = io => { if (io.Arguments is not ["child"]) io.Out.WriteLine(io.Again(["child"])); io.Pause(Timeout.Infinite); return 0; },
        ["idles"] = io => { io.Pause(Timeout.Infinite); return 0; },
    };

    readonly MemoryProcesses processes = new(spec => Programs.GetValueOrDefault(spec.Program));

    protected override IProcesses Processes => processes;

    ProcessSpec Spec(string program, params string[] arguments) => new(program, arguments, Dir.Path, new Dictionary<string, string?>(), false, null);

    protected override ProcessSpec Says(string output, string error, int code) => Spec("says", output, error, code.ToString());
    protected override ProcessSpec Echoes() => Spec("echoes");
    protected override ProcessSpec Hexes() => Spec("hexes");
    protected override ProcessSpec Prints(params string[] variables) => Spec("prints", variables);
    protected override ProcessSpec Where() => Spec("where");
    protected override ProcessSpec Parent() => Spec("parent");
    protected override ProcessSpec Idles() => Spec("idles");
    protected override Task Ended(string named) => processes.ExitOf(int.Parse(named));
}
