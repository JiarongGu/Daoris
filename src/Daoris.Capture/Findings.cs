using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Captures;

record WireFrame(int Index, Side Side, JsonObject Body)
{
    public static IEnumerable<WireFrame> Read(IEnumerable<Line> lines)
    {
        foreach (var (index, line) in lines.Index())
        {
            if (line.Side is not (Side.In or Side.Out)) continue;
            JsonNode? body;
            try { body = JsonNode.Parse(line.Wire); }
            catch (JsonException) { continue; }
            if (body is JsonObject frame) yield return new(index, line.Side, frame);
        }
    }
}


sealed record Evidence(int Run, WireFrame[] Frames, List<Trial> Trials, List<Report> Reports,
    Dictionary<string, int> Appeared, string Folder, int[] Bad, int Length)
{
    public readonly List<RecordedEffect> Effects = [];
    public IEnumerable<WireFrame> During(Trial trial)
    {
        var next = Trials.FirstOrDefault(t => t.FirstLine > trial.FirstLine)?.FirstLine ?? Length;
        return Frames.Where(f => f.Index >= trial.FirstLine && f.Index < next);
    }
}

abstract class Findings(string product)
{
    protected readonly List<string> report = [];
    protected string? limited;
    public bool Passed { get; private set; } = true;
    public bool CanResume { get; protected set; }

    public void Check(bool ok, string fact)
    {
        Passed &= ok;
        report.Add((ok ? "PASS " : "FAIL ") + fact);
    }


    protected abstract string Version(Evidence evidence);
    protected abstract void Inspect(Evidence evidence);
    protected virtual void Summarise() { }

    public Recording Examine(int run, string[] args, List<Line> lines, List<Trial> trials,
        List<Report> reports, Dictionary<string, int> appeared, string folder, bool complete)
    {
        if (reports.OfType<LimitHit>().FirstOrDefault() is { } limit)
        {
            limited = limit.Resets is { } reset
                ? FormattableString.Invariant($"The account is limited until {reset.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC.")
                : "The account is limited, reset time unknown.";
        }
        var frames = WireFrame.Read(lines).ToArray();
        var bad = reports.OfType<Malformed>().Select(m => lines.FindIndex(l => l.Wire == m.Raw) + 1).ToArray();
        var models = reports.OfType<Ran>().Select(r => r.Model).OfType<string>().Distinct().ToArray();
        var evidence = new Evidence(run, frames, trials, reports, appeared, folder, bad, lines.Count);
        var cli = Version(evidence);
        report.Add($"Run {run}, {product} {cli}, model {string.Join(", ", models)}");
        Check(bad.Length == 0, $"run {run} codec" + (bad.Length == 0 ? "" : $" contradicted at lines {string.Join(", ", bad)}"));
        Check(lines.LastOrDefault()?.Side == Side.Exit && complete, $"run {run} complete with exit");
        Inspect(evidence);
        return new(cli, [.. lines]) { Arguments = args, Effects = [.. evidence.Effects.OrderBy(e => e.After)] };
    }

    public CaptureSet Finish(List<Recording> tapes)
    {
        if (limited != null) return new([.. tapes], [limited], false);
        Summarise();
        return new([.. tapes], [.. report], Passed);
    }
}
