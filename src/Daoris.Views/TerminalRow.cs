using System.Globalization;
using System.Text;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary><paramref name="Start"/> counts the characters of the output let go of before the row's text, so a page that
/// already holds them joins the next piece exactly where the last one ended.</summary>
/// <param name="Command">What runs, written so that each argument can be told from the next.</param>
public sealed record TerminalView(string Operation, string Command, long Start, string? Problem);

/// <summary>Keep the latest command per session across visits. Join the two UTF-8 streams in
/// observation order and materialize the bounded tail only at paint time.</summary>
sealed class TerminalRow
{
    const int Limit = 65536;
    readonly StringBuilder output = new();
    CommandUpdate? last;
    long start;
    bool available;
    DateTimeOffset since, at;
    long version;
    Row? painted;

    public void Apply(CommandUpdate update, DateTimeOffset now)
    {
        if (update.Phase == CommandPhase.Permission)
        {
            since = now;
            output.Clear();
            start = 0;
        }
        else if (last?.Operation != update.Operation) return;
        if (update.Output is { } text)
        {
            output.Append(text);
            if (output.Length > Limit)
            {
                var cut = output.Length - Limit;
                if (char.IsLowSurrogate(output[cut])) cut++;
                output.Remove(0, cut);
                start += cut;
            }
        }
        at = now;
        last = update.After(last);
        painted = null;
    }

    public Row Project(Session session)
    {
        if (painted is not null && available == session.CanRunCommand) return painted;
        available = session.CanRunCommand;
        var state = last?.Phase.ToString().ToLowerInvariant() ?? "idle";
        return painted = new($"terminal/{session.Id}", "terminal", ++version, new("inspect.terminal"), since, at, new(0))
        {
            Text = output.ToString(),
            State = new($"terminal.{state}", last switch
            {
                { Code: { } code } => new Dictionary<string, string> { ["code"] = code.ToString(CultureInfo.InvariantCulture) },
                { Phase: CommandPhase.Missing } => new Dictionary<string, string> { ["program"] = last.Argv![0] },
                _ => null,
            }),
            Signal = last switch
            {
                null or { Phase: CommandPhase.Stopped } => Views.Signal.Rest,
                { Phase: CommandPhase.Exited, Code: 0 } => Views.Signal.Ok,
                { Phase: CommandPhase.Exited or CommandPhase.Failed or CommandPhase.Missing or CommandPhase.Timeout or CommandPhase.Denied } => Views.Signal.Fail,
                _ => Views.Signal.Live,
            },
            Terminal = last is null ? null : new(last.Operation, last.Line, start, last.Problem),
            Acts = CommandUpdate.Offered(available, last),
        };
    }
}
