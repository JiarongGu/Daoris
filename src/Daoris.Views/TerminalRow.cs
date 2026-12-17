using System.Globalization;
using System.Text;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record TerminalView(string Operation, IReadOnlyList<string> Argv, bool Truncated, string? Problem);

/// <summary>Keep the latest command per session across visits. Join the two UTF-8 streams in
/// observation order and materialize the bounded tail only at paint time.</summary>
sealed class TerminalRow
{
    const int Limit = 65536;
    readonly StringBuilder output = new();
    CommandUpdate? last;
    bool truncated, available;
    DateTimeOffset since, at;
    long version;
    Row? painted;

    public void Apply(CommandUpdate update, DateTimeOffset now)
    {
        if (update.Phase == CommandPhase.Permission)
        {
            since = now;
            output.Clear();
            truncated = false;
        }
        else if (last?.Operation != update.Operation) return;
        if (update.Output is { } text)
        {
            output.Append(text);
            if (output.Length > Limit)
            {
                var cut = output.Length - Limit;
                output.Remove(0, cut + (char.IsLowSurrogate(output[cut]) ? 1 : 0));
                truncated = true;
            }
        }
        at = now;
        last = update.Phase == CommandPhase.Running && last?.InputClosed == true ? update with { InputClosed = true } : update;
        painted = null;
    }

    public Row Project(Session session)
    {
        if (painted is not null && available == session.CanRunCommand) return painted;
        available = session.CanRunCommand;
        var phase = last?.Phase;
        var active = phase is CommandPhase.Permission or CommandPhase.Queued or CommandPhase.Starting or CommandPhase.Running;
        var state = phase?.ToString().ToLowerInvariant() ?? "idle";
        return painted = new($"terminal/{session.Id}", "terminal", ++version, new("inspect.terminal"), since, at, new(0))
        {
            Text = output.ToString(),
            State = new($"terminal.{state}", last?.Code is { } code
                ? new Dictionary<string, string> { ["code"] = code.ToString(CultureInfo.InvariantCulture) } : null),
            Terminal = last is null ? null : new(last.Operation, last.Argv!, truncated, last.Problem),
            Acts = !available ? [] : !active ? ["run"] : phase == CommandPhase.Running && !last!.InputClosed
                ? ["input", "eof", "cancel"] : ["cancel"],
        };
    }
}
