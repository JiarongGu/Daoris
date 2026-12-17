namespace Daoris.Runtime;

public sealed record SessionArtifact(long Seq, int Turn, DateTimeOffset At, string Kind, string? Text = null,
    string? Path = null, int? Line = null, string? Kept = null, string? NotKept = null);

/// <summary>Fold the session record, including output outside the model's current window.
/// A report replaces the previous plan or that turn's patch. A tool proposal alone produces nothing.</summary>
public sealed class SessionOutputs
{
    readonly List<SessionArtifact> outputs = [];
    readonly Dictionary<int, SessionArtifact> patches = [];
    public IReadOnlyList<PlanStep> Steps { get; private set; } = [];
    public SessionArtifact[] Artifacts => [.. outputs.Concat(patches.Values).OrderByDescending(a => a.Turn).ThenByDescending(a => a.Seq)];

    public void Observe(SessionFact fact, Session? before, Session after, long seq, DateTimeOffset at)
    {
        switch (fact)
        {
            case SessionFact.Reported report:
                if (report.Steps is not null) Steps = report.Steps;
                if (report.Patch is { } patch)
                {
                    if (patch.Length == 0) patches.Remove(report.Turn);
                    else patches[report.Turn] = new(seq, report.Turn, at, "patch", patch);
                }
                break;
            case SessionFact.ActEnded { End: ActEnd.Done } end:
                if (before?.Open.GetValueOrDefault(end.Act)?.Intent is { Files.Count: > 0 } intent)
                    Locations(intent, after.Folder, seq, at);
                var result = end.Result;
                if (result.Kept is not null || result.NotKept is not null || result.Text.Length != 0)
                    outputs.Add(new(seq, end.Act.Turn, at, "result", result.Text, Kept: result.Kept, NotKept: result.NotKept));
                break;
            case SessionFact.Closed { Result: { } words }:
                outputs.Add(new(seq, after.Turn, at, "handBack", words));
                break;
        }
    }

    void Locations(SessionFact.ActIntended intent, string folder, long seq, DateTimeOffset at)
    {
        foreach (var file in intent.Files ?? [])
        {
            outputs.Add(new(seq, intent.Act.Turn, at, intent.Class == ActClass.Read ? "read" : "output",
                Path: file.RelativeTo(folder).Path, Line: file.Line));
        }
    }
}
