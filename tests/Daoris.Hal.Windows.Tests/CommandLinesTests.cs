using System.Runtime.InteropServices;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The rules that turn a start into what Windows takes, with no process: which runner, which command line, which
/// environment block, and what cannot be carried.</summary>
public sealed class CommandLinesTests
{
    const string System32 = @"C:\Windows\System32";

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
        var plan = Assert.IsType<CommandLines.Plan.Run>(CommandLines.For(@"C:\tools\a b\tool.exe", ["first", argument, "last"], System32));
        Assert.Equal(@"C:\tools\a b\tool.exe", plan.Application);
        Assert.Equal([@"C:\tools\a b\tool.exe", "first", argument, "last"], Parsed(plan.CommandLine));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("with space", "\"with space\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("%PATH%", "\"%%cd:~,%PATH%%cd:~,%\"")]
    [InlineData("", "\"\"")]
    [InlineData(@"trail\", "\"trail\\\\\"")]
    [InlineData("a&b|c<d>e^f", "\"a&b|c<d>e^f\"")]
    [InlineData(@"C:\dir\file.txt", @"C:\dir\file.txt")]
    public void A_batch_files_argument_is_quoted_as_cmd_reads_it(string argument, string written)
    {
        var plan = Assert.IsType<CommandLines.Plan.Run>(CommandLines.For(@"C:\tools\run.cmd", [argument], System32));
        Assert.Equal(Path.Combine(System32, "cmd.exe"), plan.Application);
        Assert.Equal($"cmd.exe /e:ON /v:OFF /d /c \"\"C:\\tools\\run.cmd\" {written}\"", plan.CommandLine);
    }

    [Fact]
    public void What_cmd_cannot_carry_is_refused_and_a_kind_with_no_runner_is_not_runnable()
    {
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<CommandLines.Plan.Refused>(CommandLines.For(@"C:\a.cmd", ["line\nbreak"], System32)).Why);
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<CommandLines.Plan.Refused>(CommandLines.For(@"C:\a.bat", ["carriage\rreturn"], System32)).Why);
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<CommandLines.Plan.Refused>(CommandLines.For(@"C:\tool.exe", [new string('x', 40000)], System32)).Why);
        Assert.Equal(StartFailure.NotRunnable, Assert.IsType<CommandLines.Plan.Refused>(CommandLines.For(@"C:\notes.txt", [], System32)).Why);
        Assert.Equal(StartFailure.NotRunnable, Assert.IsType<CommandLines.Plan.Refused>(CommandLines.For(@"C:\script.ps1", [], System32)).Why);
    }

    [Fact]
    public void The_environment_block_is_sorted_as_windows_keeps_its_own_and_ends_twice()
    {
        var block = CommandLines.Block(new Dictionary<string, string> { ["b"] = "2", ["A"] = "1", ["c"] = "" });
        Assert.Equal("A=1\0b=2\0c=\0\0", block);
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
        Assert.Equal(@"C:\work\bin\tool.exe", Find(@"bin\tool.exe", "", files: [@"C:\work\bin\tool.exe"]));   // a path, from the working folder
    }
}
