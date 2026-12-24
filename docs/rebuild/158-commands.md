# 158. Commands

A command reaches Daoris as text: a project's check or landing, a line typed or pasted into a session's terminal, a
field of a console press. A plugin's program is a list already and is shown as text. In each case the same arguments
have to come out where it is read, where it is shown, and where what was shown is copied and run again. This serves
goals 7 and 10 in [the purpose](../purpose.md): what ran is what the person saw, and any project can use it.

[Daoris.Commands](../../src/Packages/Daoris.Commands/CommandLine.cs) does this alone. It references nothing, starts
nothing and is no shell. Hal starts what it returns.

## Use it

```csharp
using Daoris.Commands;

string[] argv;
try { argv = CommandLine.Program(text); }                       // one program, started without a shell
catch (CommandLineException e) when (e.Fault == LineFault.ShellSyntax)
{
    argv = CommandLine.Script(text, windows: site is null);     // a script, for a shell of the system it runs on
}
var shown = CommandLine.Write(argv);                            // CommandLine.Program(shown) gives argv again
```

| Call | Gives |
| --- | --- |
| `Program(text)` | The program and its arguments, the same on every system. Throws `CommandLineException` with its `Fault`, `Mark` and `At` |
| `Script(text, windows)` | The shell to start and what to give it |
| `Write(arguments)` | One line that `Program` reads back as these arguments |
| `Words(text)` | The words of a line that starts no program |

Who starts the program quotes each argument for the C runtime, as Hal, .NET's `ArgumentList` and Node do.
An argument list that exists already goes straight there.

## A line copied from somewhere

- Quotes hold a folder with spaces together, in any script: `"D:\我的 项目\"`, `src\"two words"\x`.
- A Linux terminal completes such a folder with backslashes: `/mnt/d/新建文件夹\ \(2\)/run.sh`. In a path that begins
  with `/`, `./`, `../` or `~/`, also after `--to=`, a backslash before a space or a symbol is read as sh reads it.
  In `src\ out\`, `D:/x\ y` and `/p:Out=bin\ /e` it ends a folder of Windows, as before.
- The wide space of Chinese and Japanese (U+3000) stays inside a path. Between words it parts them.
- `\`, `^` or a backtick alone at the end of a line goes on in the next one, and no shell is started for it.
- `&&` and `||` in quotes are text. `$HOME`, `%PATH%` and `*` stay as written where no shell is started.

## Which shell reads a script

In WSL it is bash, given the text with the line ends of Linux. On Windows it is the first of these that reads the
script as it is written:

| The script | Runs in |
| --- | --- |
| Joins nothing with `&&` or `\|\|` outside quotes | `powershell`, always there |
| Joins commands, or is something only cmd knows: `cd /d`, `%PATH%`, a quoted program path with an argument after it | `cmd`, always there, where cmd reads all of it |
| Joins commands in a way cmd would run differently | `pwsh`, PowerShell 7 |

cmd would run these differently, most of them without a word: `cd D:\work && …` stays on its drive, `x@^1.2` loses its
`^`, and what follows a line break or a `;` is dropped or taken for an argument. It has no `./tool`, `ls` or
`Get-Content`, and `$` and a backtick mean nothing to it.

The one reader does this too. `Program` refuses at the first thing only a shell acts on. `Script` has the same reading
tell it of each and goes on. So the two cannot disagree about what is in quotes.

**cmd and quotes.** Handed a script with quotes as one argument, cmd gets each quote as `\"` and splits what they held.
Such a script goes to cmd as its words. Whoever starts it puts quotes around each word with a space, and the command
line is then the one a person would have typed. The card shows `cmd /d /c git add . "&&" git commit -m "two words"`. A
script without quotes is still shown and handed over whole. `@` comes first where the script begins with a quote, since
cmd takes a quote right after `/c` away.

## Tried on real shells

On Windows 11 with code page 936, each script started through Hal, and the program wrote down what it was given:

| Script | Before | Now |
| --- | --- | --- |
| `cd /d "D:\我的 项目" && npm test` | PowerShell 7, which has no `/d`: nothing ran | cmd, in that folder |
| `"D:\我的 项目\tool.exe" a && …`, or with `> out.txt` | A parse error in either PowerShell | cmd |
| `git add . && git commit -m "修复 登录"` | Needed PowerShell 7 | cmd |
| `cd C:\Windows && tool` from `D:` | cmd ran `tool` in the old folder and reported success | PowerShell 7, in `C:\Windows` |
| `tool x@^1.2 && …` | cmd passed `x@1.2` | PowerShell 7 passes `x@^1.2` |
| `tool a \` and `&& tool b` on the next line | PowerShell 7 | cmd |
| `tool "a && b"; tool c` | Needed PowerShell 7 | Windows PowerShell |

A cmd took about 0.1 to 0.4 s for such a script, PowerShell 0.5 to 1.5 s.

The [tests](../../tests/Packages/Daoris.Commands.Tests/CommandLineTests.cs) need no shell:
`dotnet test tests/Packages/Daoris.Commands.Tests`.

## What it leaves

- A script that needs PowerShell 7 still says so where that is missing. `cd "D:\我的 项目" && …` is one. `cd /d` is not.
- cmd takes `"%ProgramFiles%\x"` or `"a&&b"` only with its quotes, and nobody writes them around a word without a space.
  Such a script goes to PowerShell. Hal could hand cmd its line untouched, which would also show every script whole.
- `我的\ 项目/x` with no `/` before the backslash reads as two words, as `src\ out` does. Put it in quotes.
- cmd and Windows PowerShell write their own messages in the system's code page. The terminal reads UTF-8, so on a
  Chinese Windows those messages can be garbled. What programs write in UTF-8 is not.
