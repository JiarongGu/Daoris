using System.Runtime.InteropServices;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The rules that turn a start into what Windows takes, with no process: which runner, which command line, which
/// environment block, and what cannot be carried.</summary>
public sealed class CommandLinesTests
{
    const string System32 = @"C:\Windows\System32", Work = @"C:\work";
    static readonly Dictionary<string, string> None = [];

    static CommandLines.Plan For(string file, IReadOnlyList<string> arguments, string folder = Work, IReadOnlyDictionary<string, string>? environment = null) =>
        CommandLines.For(file, arguments, environment ?? None, folder, System32);

    // Guest arguments from Orca's wsl-login-shell-command.test.ts. See THIRD-PARTY-NOTICES.md.
    [Theory]
    [InlineData("echo 'a b' | awk '{print $2}'")]
    [InlineData("printf '[%s]' \"\\$HOME\"")]
    [InlineData("printf '[%s]' '$PATH'")]
    [InlineData("printf \"[%s]\" \"$1\"")]
    [InlineData("x=hi; printf \"[%s]\" \"$x\"")]
    public void Wsl_exec_delivers_guest_dollars_to_the_guest_in_one_argument(string script)
    {
        const string file = System32 + @"\wsl.exe";
        string[] args = ["-d", "Spring Garden", "--exec", "/bin/sh", "-c", script, "sh", "ARG"];   // as the WSL package gives them
        var plan = Assert.IsType<CommandLines.Plan.Run>(For(file, args));
        Assert.Equal([file, .. args], Parsed(plan.CommandLine));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("with space")]
    [InlineData("with \"quotes\"")]
    [InlineData(@"trailing\")]
    [InlineData(@"with space and trailing\")]
    [InlineData("")]
    [InlineData(@"back\\slash \"" mix")]
    [InlineData("tab\there")]
    public void Each_argument_of_an_executable_reads_back_unchanged_by_the_systems_own_parser(string argument)
    {
        var plan = Assert.IsType<CommandLines.Plan.Run>(For(@"C:\tools\a b\tool.exe", ["first", argument, "last"]));
        Assert.Equal(@"C:\tools\a b\tool.exe", plan.Application);
        Assert.Equal([@"C:\tools\a b\tool.exe", "first", argument, "last"], Parsed(plan.CommandLine));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("with space", "\"with space\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("a\\\"b", "\"a\\\\\"\"b\"")]
    [InlineData("%PATH%", "\"%%cd:~,%PATH%%cd:~,%\"")]
    [InlineData("", "\"\"")]
    [InlineData(@"trail\", "\"trail\\\\\"")]
    [InlineData("a&b|c<d>e^f", "\"a&b|c<d>e^f\"")]
    [InlineData("tab\there", "\"tab\there\"")]
    [InlineData("ideographic\u3000space", "\"ideographic\u3000space\"")]
    [InlineData("no\u00A0break", "\"no\u00A0break\"")]
    [InlineData(@"C:\dir\file.txt", @"C:\dir\file.txt")]
    public void A_batch_files_argument_is_written_for_cmd_so_it_stays_one_argument(string argument, string written)
    {
        var plan = Assert.IsType<CommandLines.Plan.Run>(For(@"C:\tools\run.cmd", [argument]));
        Assert.Equal(Path.Combine(System32, "cmd.exe"), plan.Application);
        Assert.Equal($"cmd.exe /e:ON /v:OFF /d /c \"\"C:\\tools\\run.cmd\" {written}\"", plan.CommandLine);
    }

    [Fact]
    public void What_cmd_cannot_carry_is_refused_and_a_kind_with_no_runner_is_not_runnable()
    {
        StartFailure Why(CommandLines.Plan plan) => Assert.IsType<CommandLines.Plan.Refused>(plan).Why;
        Assert.Equal(StartFailure.Unrepresentable, Why(For(@"C:\a.cmd", ["line\nbreak"])));
        Assert.Equal(StartFailure.Unrepresentable, Why(For(@"C:\a.bat", ["carriage\rreturn"])));
        Assert.Equal(StartFailure.Unrepresentable, Why(For(@"C:\pct%DAORIS_PROBE%x\run.cmd", [])));   // cmd would expand the name and run another file
        Assert.Equal(StartFailure.Unrepresentable, Why(For(@"C:\tool.exe", [new string('x', 40000)])));
        Assert.Equal(StartFailure.NotRunnable, Why(For(@"C:\notes.txt", [])));
        Assert.Equal(StartFailure.NotRunnable, Why(For(@"C:\script.ps1", [])));
    }

    [Fact]
    public void A_batch_line_is_held_to_cmds_own_limit_and_an_executables_to_windows()
    {
        Assert.IsType<CommandLines.Plan.Run>(For(@"C:\a.cmd", [new string('x', 8000)]));
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<CommandLines.Plan.Refused>(For(@"C:\a.cmd", [new string('x', 8200)])).Why);
        Assert.IsType<CommandLines.Plan.Run>(For(@"C:\a.exe", [new string('x', 8200)]));
    }

    [Fact]
    public void A_batch_file_never_starts_in_a_shared_folder_that_cmd_would_trade_for_the_windows_folder()
    {
        Assert.Equal(StartFailure.NoWorkingFolder, Assert.IsType<CommandLines.Plan.Refused>(For(@"C:\a.cmd", [], folder: @"\\server\share\work")).Why);
        Assert.IsType<CommandLines.Plan.Run>(For(@"C:\a.exe", [], folder: @"\\server\share\work"));
    }

    [Fact]
    public void The_environment_block_is_sorted_as_windows_keeps_its_own_and_names_differing_only_in_case_are_refused()
    {
        var plan = Assert.IsType<CommandLines.Plan.Run>(For(@"C:\a.exe", [], environment: new Dictionary<string, string> { ["b"] = "2", ["A"] = "1", ["c"] = "" }));
        Assert.Equal("A=1\0b=2\0c=\0\0", plan.Environment);
        Assert.Equal("\0\0", Assert.IsType<CommandLines.Plan.Run>(For(@"C:\a.exe", [])).Environment);
        var twice = For(@"C:\a.exe", [], environment: new Dictionary<string, string> { ["Path"] = "a", ["PATH"] = "b" });
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<CommandLines.Plan.Refused>(twice).Why);
    }

    static string[] Parsed(string commandLine)
    {
        var argv = CommandLineToArgvW(commandLine, out var count);
        try { return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!)]; }
        finally { LocalFree(argv); }
    }

    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}

/// <summary>Finding a program as Windows' shell would, on the environment given, with no disk: the places are a set.</summary>
public sealed class ProgramSearchTests
{
    static string? Find(string program, string path, string folder = @"C:\work", string? pathext = null, params string[] files)
    {
        var environment = new Dictionary<string, string> { ["PATH"] = path };
        if (pathext is not null) environment["PATHEXT"] = pathext;
        var there = files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ProgramSearch.Find(program, environment, folder, there.Contains);
    }

    [Fact]
    public void A_bare_name_takes_each_of_pathext_in_each_folder_of_the_path_in_order()
    {
        Assert.Equal(@"C:\b\tool.CMD", Find("tool", @"C:\a;C:\b", files: [@"C:\b\tool.CMD", @"C:\c\tool.exe"]));
        Assert.Equal(@"C:\a\tool.EXE", Find("tool", @"C:\a;C:\b", files: [@"C:\a\tool.EXE", @"C:\b\tool.CMD"]));
        Assert.Equal(@"C:\a\tool.BAT", Find("tool", @"C:\a", pathext: ".BAT;.EXE", files: [@"C:\a\tool.EXE", @"C:\a\tool.BAT"]));
        Assert.Equal(@"C:\a\tool.EXE", Find("tool", @"C:\a", pathext: "", files: [@"C:\a\tool.EXE"]));   // an empty PATHEXT is the default's
    }

    [Fact]
    public void A_launcher_beside_a_file_of_the_same_name_with_no_extension_is_what_runs()
    {
        Assert.Equal(@"C:\npm\tool.CMD", Find("tool", @"C:\npm", files: [@"C:\npm\tool", @"C:\npm\tool.CMD"]));
        Assert.Equal(@"C:\npm\tool.CMD", Find(@"C:\npm\tool", "", files: [@"C:\npm\tool", @"C:\npm\tool.CMD"]));
        Assert.Equal(@"C:\npm\tool", Find(@"C:\npm\tool", "", files: [@"C:\npm\tool"]));   // alone, it is the file named: not runnable, not missing
    }

    [Fact]
    public void A_name_with_an_extension_of_pathext_is_looked_for_exactly_and_another_extension_also_with_each()
    {
        Assert.Equal(@"C:\b\tool.exe", Find("tool.exe", @"C:\a;C:\b", files: [@"C:\a\tool.exe.exe", @"C:\b\tool.exe"]));
        Assert.Equal(@"C:\a\Daoris.Testing.EXE", Find("Daoris.Testing", @"C:\a", files: [@"C:\a\Daoris.Testing.EXE"]));
    }

    [Fact]
    public void The_working_folder_relative_entries_and_quotes_on_the_path_are_handled_as_the_shell_does()
    {
        Assert.Null(Find("tool", "", files: [@"C:\work\tool.exe"]));                     // never the working folder
        Assert.Null(Find("tool", @"relative;.\here", files: [@"C:\work\relative\tool.exe"])); // only fully qualified folders
        Assert.Equal(@"C:\with space\tool.EXE", Find("tool", "\"C:\\with space\"", files: [@"C:\with space\tool.EXE"]));
        Assert.Equal(@"C:\SDK;Tools\tool.EXE", Find("tool", "\"C:\\SDK;Tools\";C:\\SDK", files: [@"C:\SDK;Tools\tool.EXE", @"C:\SDK\tool.EXE"]));
        Assert.Equal(@"C:\work\bin\tool.exe", Find(@"bin\tool.exe", "", files: [@"C:\work\bin\tool.exe"]));   // a path, from the working folder
        Assert.Null(Find(@"C:\" + new string('d', 40000) + @"\tool.exe", ""));             // a path no system takes is nowhere
    }
}
