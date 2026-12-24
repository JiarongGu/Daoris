using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

/// <summary>An act as the record tells it. Its line carries what a reader needs to follow it. The rest is read from here when the line is opened or searched.</summary>
sealed record Act(SessionFact.ActIntended Intent)
{
    /// <summary>One read carries this much of each text, and three times as much of patches.</summary>
    const int Most = 64 << 10;

    public ActAbout About { get; init; } = Intent.About ?? new(Deed.Other);
    public Entry? Result { get; init; }
    public long Seq { get; init; }
    public bool Failed { get; init; }

    public bool Door => Intent.Door is not null;
    public Deed Does => Intent.Door is null ? About.Does : Intent.Door == Session.HelperStart ? Deed.Delegate : Deed.Other;
    public bool Changes => Does is Deed.Write or Deed.Edit or Deed.Delete or Deed.Move;
    IReadOnlyList<FileLocation> Files => Intent.Files ?? [];
    /// <summary>What it touched, for counting files once however often they were touched.</summary>
    public IEnumerable<string> Places => Files.Count == 0 ? [Intent.Act.ToString()] : Files.Select(f => f.Path);

    public Row Line(Row row)
    {
        // A command or a search is known by its own text, even where the provider also names files it may touch.
        var files = Does is Deed.Run or Deed.Search or Deed.Fetch or Deed.WebSearch ? [] : Files;
        var prose = Door || Does is Deed.Delegate or Deed.Plan;
        return row with
        {
            Words = Intent.Door is { } door ? Words.Act(RuntimeProtocol.Act(door)) : new($"act.{JsonNamingPolicy.CamelCase.ConvertName(Does.ToString())}"),
            Text = Passage.OneLine(Door ? Asked(Intent.Input) : prose ? About.Subject ?? About.Note : Does is Deed.Run or Deed.Other ? About.Note : null),
            Delta = Changed(),
            Did = new(Does)
            {
                Tool = Door || Does != Deed.Other ? null : About.Tool,
                Code = prose ? null : Passage.OneLine(About.Subject),
                Within = About.Within,
                Path = files.Count == 0 ? null : files[0].Path,
                Line = files.Count == 0 ? null : files[0].Line,
                To = files.Count == 0 ? null : files[0].To,
                Files = files.Count > 1 ? files.Count : null,
                Excerpt = Failed ? Excerpt(Result!.Text) : null,
                Child = row.Did?.Child,
            },
        };
    }

    Delta? Changed()
    {
        int added = 0, removed = 0;
        foreach (var file in Files)
            foreach (var line in (file.Patch ?? "").AsSpan().EnumerateLines())
            {
                if (line.StartsWith("+") && !line.StartsWith("+++ ")) added++;
                else if (line.StartsWith("-") && !line.StartsWith("--- ")) removed++;
            }
        return added + removed == 0 ? null : new(added, removed);
    }

    // A command says what went wrong at its end. Any other tool says it first.
    string? Excerpt(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? null : Passage.OneLine(lines[Does == Deed.Run ? ^1 : 0]);
    }

    // A door takes its words as text, or as an object that names them.
    static string? Asked(string input)
    {
        if (!input.StartsWith('{')) return input;
        try
        {
            using var ask = JsonDocument.Parse(input);
            string? any = null;
            foreach (var field in ask.RootElement.EnumerateObject().Where(f => f.Value.ValueKind == JsonValueKind.String))
            {
                if (field.Name is "brief" or "text" or "result") return field.Value.GetString();
                any ??= field.Value.GetString();
            }
            return any;
        }
        catch (JsonException) { return input; }
    }

    public ActDetail Detail()
    {
        var (cut, left) = (false, 3 * Most);
        string Fit(string text, int most)
        {
            cut |= text.Length > most;
            return Passage.Head(text, most);
        }
        FileLocation Patch(FileLocation file)
        {
            if (file.Patch is null) return file;
            var patch = Fit(file.Patch, Math.Min(Most, left));
            left -= patch.Length;
            return file with { Patch = patch };
        }
        var detail = new ActDetail(Words.Status(Intent.Class), Words.Status(Intent.Caught), Fit(Intent.Input, Most), [.. Files.Select(Patch)],
            Result is null ? null : Fit(Result.Text, Most))
            { Kept = Result?.Blob is null ? null : Seq, NotKept = Result?.NotKept };
        return detail with { Cut = cut };
    }

    /// <summary>What the line shows, then what it only opens to.</summary>
    public IEnumerable<(string? Text, bool Inside)> Said(Row line) =>
        [(line.Text, false), (line.Did!.Path, false), (line.Did.Code, false), (line.Did.To, false), (Result?.Text, true), (Intent.Input, true)];
}
