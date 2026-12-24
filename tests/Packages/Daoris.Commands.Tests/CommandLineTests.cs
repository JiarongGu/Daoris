using System.Text;
using Xunit;

namespace Daoris.Commands.Tests;

public sealed class CommandLineTests
{
    // Backslashes, `$`, `%`, `*`, `~` and an apostrophe inside a word belong to paths, addresses and names on either system.
    [Theory]
    [InlineData("""dotnet test --filter "Name=two words" "" """, "dotnet", "test", "--filter", "Name=two words", "")]
    [InlineData("""C:\tools\run.exe "C:\two words\" \\wsl.localhost\Ubuntu\home /mnt/c/x""",
        @"C:\tools\run.exe", @"C:\two words\", @"\\wsl.localhost\Ubuntu\home", "/mnt/c/x")]
    [InlineData("""curl https://x.invalid/?a=1&b=2 O'Brien $HOME %PATH% *.cs ~/a""",
        "curl", "https://x.invalid/?a=1&b=2", "O'Brien", "$HOME", "%PATH%", "*.cs", "~/a")]
    [InlineData("""node -e 'process.exit(1)'""", "node", "-e", "process.exit(1)")]
    [InlineData("""tool --name='two words' '{"a":"b"}' "it's" pre"fix ed"'!'""", "tool", "--name=two words", """{"a":"b"}""", "it's", "prefix ed!")]
    [InlineData("""find . -exec rm {} ";" "&&" '|' ">" a=>b""", "find", ".", "-exec", "rm", "{}", ";", "&&", "|", ">", "a=>b")]
    [InlineData("sh -c 'npm test && npm run lint\necho done'\n", "sh", "-c", "npm test && npm run lint\necho done")]
    // A double quote inside an argument, as each shell's own users write it.
    [InlineData("""tool "say \"hi\"" "say \"hi\" now" "{\"a\": \"b\" }" {\"a\":1} "5\"" """, "tool", "say \"hi\"", "say \"hi\" now", """{"a": "b" }""", """{"a":1}""", "5\"")]
    [InlineData("""""tool "say ""hi""" """hi""" 'it''s' 'it'\''s' ""hi"" "" """"", "tool", "say \"hi\"", "\"hi\"", "it's", "it's", "hi", "")]
    // A quote after a folder's backslash goes on with the path, and one before a space ends it.
    [InlineData("""C:\"Program Files"\x\tool.exe src\"two words"\x "C:\a b\" "C:\c d\" y""", @"C:\Program Files\x\tool.exe", @"src\two words\x", @"C:\a b\", @"C:\c d\", "y")]
    [InlineData("""& "C:\two words\tool.exe" x""", @"C:\two words\tool.exe", "x")]
    // A symbol that parts no two commands is an argument, and so is one inside a word.
    [InlineData("find . ( -name a -o -name b ) -exec rm {} ;", "find", ".", "(", "-name", "a", "-o", "-name", "b", ")", "-exec", "rm", "{}", ";")]
    [InlineData(@"find . \( -name a \) -exec grep x {} \; -print", "find", ".", "(", "-name", "a", ")", "-exec", "grep", "x", "{}", ";", "-print")]
    [InlineData("cut -d | -f 2", "cut", "-d", "|", "-f", "2")]
    [InlineData(@"tool Name~a|Name~b -cp C:\a;C:\b x@>=1.2 >=1.2 <=3 <T> A <a@b.c> x->y", "tool", "Name~a|Name~b", "-cp", @"C:\a;C:\b", "x@>=1.2", ">=1.2", "<=3", "<T>", "A", "<a@b.c>", "x->y")]
    [InlineData("curl x \\\r\n  -H 'a: b' `\n -v ^\n -s", "curl", "x", "-H", "a: b", "-v", "-s")]
    // A folder as a Linux terminal completes it, and beside it the two folders of Windows that look alike.
    [InlineData(@"/mnt/d/新建文件夹\ \(2\)/run.sh --to=~/我的\ 项目/a\&b ./it\'s\ \[1\]/x", "/mnt/d/新建文件夹 (2)/run.sh", "--to=~/我的 项目/a&b", "./it's [1]/x")]
    [InlineData(@"robocopy src\ D:/out\ /p:Out=bin\ /e", "robocopy", @"src\", @"D:/out\", @"/p:Out=bin\", "/e")]
    // The wide space of a Chinese or Japanese name belongs to its path. Between words it parts them, as typed by mistake.
    [InlineData("tool\u3000D:\\资料\u3000甲\\x.txt b", "tool", "D:\\资料\u3000甲\\x.txt", "b")]
    [InlineData("""D:\ไฟล์\"two words"\x.exe D:\资料（一）\"新 项目"\y""", @"D:\ไฟล์\two words\x.exe", @"D:\资料（一）\新 项目\y")]
    public void A_line_names_a_program_and_its_arguments(string line, params string[] arguments) =>
        Assert.Equal(arguments, CommandLine.Program(line));

    [Theory]
    [InlineData("""tool "two words""", LineFault.OpenQuote)]
    [InlineData("""tool 'two words""", LineFault.OpenQuote)]
    [InlineData("""tool "say \"hi\" """, LineFault.OpenQuote)]
    [InlineData("""tool "5\" pipe" """, LineFault.OpenQuote)]
    [InlineData("npm test && npm run lint", LineFault.ShellSyntax)]
    [InlineData("npm test ; npm run lint", LineFault.ShellSyntax)]
    [InlineData("npm test || true", LineFault.ShellSyntax)]
    [InlineData("dir | findstr x", LineFault.ShellSyntax)]
    [InlineData("node -e 'process.exit(0)'; node -e 'process.exit(1)'", LineFault.ShellSyntax)]
    [InlineData("tool --all; tool --more", LineFault.ShellSyntax)]
    [InlineData("tool --all;", LineFault.ShellSyntax)]
    [InlineData("tool --all&&tool --more", LineFault.ShellSyntax)]
    [InlineData("dir |findstr x", LineFault.ShellSyntax)]
    [InlineData("tool serve &", LineFault.ShellSyntax)]
    [InlineData("tool <cases.txt", LineFault.ShellSyntax)]
    [InlineData("tool --at=$(git rev-parse HEAD)", LineFault.ShellSyntax)]
    [InlineData("CI=1 npm test", LineFault.ShellSyntax)]
    [InlineData("npm test 2>&1", LineFault.ShellSyntax)]
    [InlineData("npm test >out.txt", LineFault.ShellSyntax)]
    [InlineData("sort < in.txt", LineFault.ShellSyntax)]
    [InlineData("npm test\nnpm run lint", LineFault.ShellSyntax)]
    [InlineData(" ", LineFault.NoProgram)]
    [InlineData("""" "" x """", LineFault.NoProgram)]
    public void A_line_that_would_run_as_something_else_is_refused(string line, LineFault why) =>
        Assert.Equal(why, Assert.Throws<CommandLineException>(() => CommandLine.Program(line)).Fault);

    // The refusal shows what to write, and it runs as shown.
    [Theory]
    [InlineData("npm test && npm run lint", "`&&`", "cmd /d /c \"npm test && npm run lint\"", "bash -c \"npm test && npm run lint\"")]
    [InlineData("npm test 2>&1", "`2>&1`", "powershell -NoProfile -Command \"npm test 2>&1\"", "bash -c \"npm test 2>&1\"")]
    public void A_refusal_gives_the_line_that_hands_it_to_a_shell(string line, string syntax, params string[] offered)
    {
        var refused = Assert.Throws<CommandLineException>(() => CommandLine.Program(line));
        Assert.Contains(syntax, refused.Message);
        Assert.All(offered, written =>
        {
            Assert.Contains(written, refused.Message);
            Assert.Equal(line, CommandLine.Program(written)[^1]);
        });
    }

    // Where neither PowerShell 5 nor cmd reads the script as it is written, it takes PowerShell 7.
    [Theory]
    [InlineData("npm test && npm run lint", "cmd")]
    [InlineData("npm test || npm run lint > out.txt", "cmd")]
    [InlineData("npm test; npm run lint", "powershell")]
    [InlineData("npm test\nnpm run lint", "powershell")]
    [InlineData("npm test && npm run lint; npm run build", "pwsh")]
    [InlineData("npm test &&\nnpm run lint", "pwsh")]
    // Quoted, `&&` joins nothing.
    [InlineData("node a.mjs \"a && b\"; node b.mjs '||'", "powershell")]
    [InlineData("node a.mjs `\"a && node b.mjs", "pwsh")]
    // cmd stays on its drive, takes a `^` for its own and has no `./tool` or `ls`.
    [InlineData(@"cd D:\work && npm test", "pwsh")]
    [InlineData("""cd "D:\我的 项目" && npm test""", "pwsh")]
    [InlineData("npm i x@^1.2 && npm test", "pwsh")]
    [InlineData("echo a ^& b && npm test", "cmd")]
    [InlineData("./gradlew build && npm test", "pwsh")]
    [InlineData("npm test && ls src", "pwsh")]
    [InlineData("npm test && npm run lint | Select-String x", "pwsh")]
    [InlineData("""& "D:\我的 项目\tool.exe" a && npm test""", "pwsh")]
    [InlineData("npm test && echo \"$HOME\"", "pwsh")]
    // Only cmd takes these for what they are.
    [InlineData("echo %USERPROFILE% > out.txt", "cmd")]
    [InlineData("git log --format=%H%n%an | Select-String x", "powershell")]
    [InlineData(@"cd /d D:\work & npm test", "cmd")]
    [InlineData("\"a b\" > out.txt", "powershell")]
    // What Hal would hand to cmd without its quotes.
    [InlineData("tool \"a&&b\" && npm test", "pwsh")]
    [InlineData("""type "%USERPROFILE%\a.txt" && npm test""", "pwsh")]
    public void A_script_goes_whole_to_a_shell_that_can_read_it(string script, string windows)
    {
        Assert.Equal((windows, script), (CommandLine.Script(script, windows: true)[0], CommandLine.Script(script, windows: true)[^1]));
        Assert.Equal(["bash", "-c", script], CommandLine.Script(script, windows: false));
    }

    // The words of a script with quotes or a line that goes on, since Hal writes the quotes cmd reads around each.
    [Theory]
    [InlineData("""cd /d "D:\我的 项目" && npm test""", "cd", "/d", @"D:\我的 项目", "&&", "npm", "test")]
    [InlineData("""git add . && git commit -m '修复 登录'""", "git", "add", ".", "&&", "git", "commit", "-m", "修复 登录")]
    [InlineData("\"D:\\我的 项目\\tool.exe\" \"a && b\" > out.txt", "@", @"D:\我的 项目\tool.exe", "a && b", ">", "out.txt")]
    [InlineData("npm test \\\r\n  && npm run lint -- \\\n  --fix\n", "npm", "test", "&&", "npm", "run", "lint", "--", "--fix")]
    public void Cmd_is_given_the_words_of_a_script_it_reads_no_other_way(string script, params string[] words)
    {
        var started = CommandLine.Script(script, windows: true);
        Assert.Equal(["cmd", "/d", "/c", .. words], started);
        Assert.Equal(started, CommandLine.Program(CommandLine.Write(started)));   // shown, copied and run again
    }

    // sh takes the `\r` of a line copied from Windows for a part of its last word.
    [Fact]
    public void A_script_for_Linux_ends_its_lines_as_Linux_does() =>
        Assert.Equal(["bash", "-c", "make \\\n  all\nmake test"], CommandLine.Script("make \\\r\n  all\r\nmake test", windows: false));

    [Fact]
    public void An_open_quote_is_named_with_its_place()
    {
        var refused = Assert.Throws<CommandLineException>(() => CommandLine.Program("tool 'two words"));
        Assert.Equal(("'", 6), (refused.Mark, refused.At));
    }

    // Fields of a console press are words too, and no program is started from them.
    [Fact]
    public void Words_alone_may_hold_what_only_a_command_refuses() =>
        Assert.Equal(["text=a b", "|", "to="], CommandLine.Words("""text="a b" | to="""));

    [Fact]
    public void What_is_written_reads_back_the_same()
    {
        Assert.Equal("""tool "two words" "" 'say "hi"' C:\a "C:\b c\" "it's" "&&" ">x" """.TrimEnd(),
            CommandLine.Write(["tool", "two words", "", "say \"hi\"", @"C:\a", @"C:\b c\", "it's", "&&", ">x"]));
        string[] odd = ["/a/b\\", "x", "./a\\#b", "/a\\[1]", "D:\\资料\u3000甲\\", "${ROOT}/资料 (一)/s.js", "a\r\nb"];
        Assert.Equal(["tool", .. odd], CommandLine.Program(CommandLine.Write(["tool", .. odd])));
        Assert.Equal("""bash -c 'for x in a ''b c''; do echo "$x"; done'""", CommandLine.Write(["bash", "-c", "for x in a 'b c'; do echo \"$x\"; done"]));
        var random = new Random(6454);
        const string letters = "a/=\\\"' \n&|<>;$(`^[\u3000";
        for (var round = 0; round < 20_000; round++)
        {
            string[] arguments = [round % 2 == 0 ? "tool" : "A=b", .. Enumerable.Range(0, random.Next(1, 4)).Select(_ =>
                new string([.. Enumerable.Range(0, random.Next(0, 7)).Select(_ => letters[random.Next(letters.Length)])]))];
            Assert.Equal(arguments, CommandLine.Program(CommandLine.Write(arguments)));
        }
    }

    // Every argument quoted the way the C runtime and sh read it: refused at worst, never another command. A backslash that ends one is a
    // folder's, which those write twice.
    [Fact]
    public void An_escaped_quote_is_never_taken_for_something_else()
    {
        var random = new Random(6454);
        const string letters = "ab \"";
        for (var round = 0; round < 20_000; round++)
        {
            string[] arguments = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ =>
                new string([.. Enumerable.Range(0, random.Next(0, 6)).Select(_ => letters[random.Next(letters.Length)])]))];
            var line = new StringBuilder("tool");
            foreach (var argument in arguments) line.Append(" \"").Append(argument.Replace("\"", "\\\"")).Append('"');
            string[] read;
            try { read = CommandLine.Program(line.ToString()); }
            catch (CommandLineException) { Assert.Contains(arguments, a => a.Contains('"')); continue; }
            Assert.Equal(["tool", .. arguments], read);
        }
    }
}
