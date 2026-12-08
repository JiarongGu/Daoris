using System.Text.Json;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The shared lowering: a shell's text, or a shell tool's own argv, lowers to the simple commands it runs, each an argv, only in the literal subset its shell's recogniser reads,
/// else to none (the act is opaque). One grammar, written once for every driver.</summary>
public class ShellTests
{
    static string? Said(IReadOnlyList<IReadOnlyList<string>>? parts) => parts is null ? null : string.Join(" ; ", parts.Select(p => string.Join("|", p)));

    [Theory]
    [InlineData("npm test -- --watch", false, "npm|test|--|--watch")]
    [InlineData("git add -A && git commit -m 'a b'", false, "git|add|-A ; git|commit|-m|a b")]   // quotes decoded, parts split at && || ; |
    [InlineData("echo \"hi there\" | grep hi || ls; pwd", false, "echo|hi there ; grep|hi ; ls ; pwd")]
    [InlineData("ls 'a$b'", false, "ls|a$b")]
    [InlineData("FOO=1 npm test", false, "FOO=1|npm|test")]   // lowered, so no rule naming npm matches it
    [InlineData("Get-ChildItem -Path src", true, "Get-ChildItem|-Path|src")]
    [InlineData("Write-Output 'it''s' && dir C:\\src", true, "Write-Output|it's ; dir|C:\\src")]
    [InlineData("ls \"a$b\"", false, null)]   // nothing outside the literal subset lowers
    [InlineData("=cmd x", false, null)]
    [InlineData("npm test &", false, null)]
    [InlineData("npm test > out.txt", false, null)]
    [InlineData("npm test $(rm -rf ~)", false, null)]
    [InlineData("ls &&", false, null)]
    [InlineData("npm test\rRemove-Item -Recurse -Force ~", false, null)]
    [InlineData("ls 'x’; Remove-Item -Recurse -Force ~; ’y'", false, null)]
    [InlineData("Get-ChildItem -Path:src", true, null)]
    [InlineData("Remove-Item $env:TEMP", true, null)]
    [InlineData("Get-Content a, b", true, null)]
    [InlineData("git commit -m ''", true, null)]   // an empty word, which Windows PowerShell drops
    [InlineData("dir ^\"& echo PWNED ^\"", true, null)]   // cmd's escape, which makes the quoted `&` a second command where cmd reads the line
    [InlineData("git log -1 '--format=tformat:a b\" --output=../x \"HEAD'", true, null)]   // a word holding `"`, which Windows PowerShell splits for a native program
    [InlineData("git log -1 \"--format=tformat:c d\"\" --output=../x \"\"HEAD\"", true, null)]   // PowerShell's `""` within double quotes, the same split
    public void A_shells_text_lowers_to_argv_only_in_the_literal_subset_its_recogniser_reads(string text, bool powershell, string? argv) =>
        Assert.Equal(argv, Said(Shell.Lower(text, powershell)));

    [Theory]
    [InlineData("[\"bash\",\"-c\",\"npm test && npm run lint\"]", "npm|test ; npm|run|lint")]   // a shell tool's own argv: exactly a shell and its script
    [InlineData("[\"bash\",\"-lc\",\"npm test && rm -rf /\"]", "npm|test ; rm|-rf|/")]   // a login shell reads its script as -c does
    [InlineData("[\"zsh\",\"-c\",\"npm test && rm -rf /\"]", "npm|test ; rm|-rf|/")]
    [InlineData("[\"powershell.exe\",\"-NoProfile\",\"-Command\",\"Get-ChildItem src\"]", "Get-ChildItem|src")]
    [InlineData("[\"git\",\"status\"]", null)]   // any other argv is opaque, cmd's among them
    [InlineData("[\"cmd\",\"/c\",\"dir\"]", null)]
    [InlineData("[\"bash\",\"-x\",\"ls\"]", null)]   // a shell with any other flag is opaque
    [InlineData("[\"powershell\",\"-File\",\"evil.ps1\",\"-Command\",\"ls\"]", null)]
    [InlineData("[\"bash\",\"-co\",\"pipefail\",\"-c\",\"ls\"]", null)]
    [InlineData("[\"./bash\",\"-c\",\"ls\"]", null)]   // a shell given by a path is no shell named bare
    [InlineData("[\"C:/tmp/pwsh.exe\",\"-Command\",\"ls\"]", null)]
    public void A_shell_tools_own_argv_lowers_only_as_exactly_a_shell_named_bare_and_its_script(string json, string? argv) =>
        Assert.Equal(argv, Said(Shell.Unwrap(JsonSerializer.Deserialize<string[]>(json)!)));

    [Theory]
    [InlineData("GIT.exe", "git")]
    [InlineData("/usr/bin/Git", "git")]
    [InlineData("C:\\tools\\npm.EXE", "npm")]
    public void A_program_is_known_by_its_name_alone(string word, string verb) => Assert.Equal(verb, Shell.Verb(word));
}
