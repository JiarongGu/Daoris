using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Daoris.Runtime;

/// <summary>The numbers a reader sees, shared by the agent and its conversation. Reserve the versions
/// already stated in the words before filling in the ones the person gave without a number.</summary>
public sealed class FileRevisions
{
    readonly Dictionary<string, int> highest = new(StringComparer.Ordinal);
    readonly Dictionary<(string Name, string Content), int> revisions = [];
    readonly HashSet<(string Name, int Revision)> used = [];

    // A question may bring version 2 before version 1 or refer to either again. Only a collision with different
    // contents calls for a fresh number. One index serves incoming files and those about to go to the same reader.
    public int Number(NamedFile file)
    {
        var key = (file.Name, file.Content);
        if (revisions.TryGetValue(key, out var revision)) return revision;
        revision = used.Contains((file.Name, file.Revision)) ? Next(file.Name) : file.Revision;
        revisions.Add(key, revision);
        used.Add((file.Name, revision));
        highest[file.Name] = Math.Max(revision, highest.GetValueOrDefault(file.Name));
        return revision;
    }

    public int Next(string name) => highest.GetValueOrDefault(name) + 1;

    public void Reserve(string words, IReadOnlyList<NamedFile> files)
    {
        foreach (var file in files)
            if (words.Contains(file.Opening, StringComparison.Ordinal)) Number(file);
    }
}

/// <summary>A file as the words to an agent name it: under its name, with its version and who gave it, either its text as given or where the agent opens
/// it. Work writes files so into a brief, the host into what the person says and the runtime into a question, and whoever reads those words later finds
/// the same files again.</summary>
public sealed record NamedFile(string Name, int Revision, string Text)
{
    /// <summary>The file as Daoris keeps it. Its text is then empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public KeptFile? File { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? From { get; init; }

    /// <summary>The version it has where it came from, if whoever it was given to knows it under another one. The words to them name only theirs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Known { get; init; }

    [JsonIgnore] public string Label => $"{Name}, version {Revision}";
    /// <summary>The same file for whoever gave it: under the version they know, with the other one beside it where the two differ.</summary>
    [JsonIgnore] public string Sent => Known is { } known ? $"{Name}, version {known} (version {Revision} to the one asked)" : Label;
    [JsonIgnore] public string Origin => From is null ? "" : $", from {From}";
    /// <summary>The line it stands under in the words.</summary>
    [JsonIgnore] public string Opening => $"[Material {Label}{Origin}]\n";
    /// <summary>What it holds, as far as two of one name are told apart. A kept file never changes, so its path stands for its bytes.</summary>
    [JsonIgnore] public string Content => File?.Path ?? Text;

    /// <summary>The file as an agent reads it, after the words it goes with.</summary>
    public string Written() => $"\n\n{Opening}{(File is { } file ? Opens(file) : Text)}\n[End of material {Name}]";

    static string Opens(KeptFile file) => $"Open the file at {file.Place}";

    static readonly Regex Openings = new(
        @"(?:^|\n)\[Material (?<name>[^\n]+), version (?<revision>\d{1,9})(?:, from (?<from>[^\]\n]+))?\]\n", RegexOptions.CultureInvariant);

    /// <summary>What an agent was told, as it was given: the words alone, and the files with them, those the text carries as <see cref="Written"/> has them
    /// and those that only went along.</summary>
    public static (string Words, ImmutableList<NamedFile> Files) Read(string text, IReadOnlyList<KeptFile>? files) =>
        Read(text, files, out _);

    /// <summary>Where a continuous batch at the very end starts, for a reader showing the files separately.
    /// An inline or quoted block followed by prose leaves the entire message visible.</summary>
    public static (string Words, ImmutableList<NamedFile> Files) Read(string text, IReadOnlyList<KeptFile>? files, out int? messageEnd)
    {
        messageEnd = null;
        var words = new StringBuilder();
        var end = 0;
        var byPlace = new Dictionary<string, KeptFile>(StringComparer.Ordinal);
        if (files is not null)
            foreach (var file in files) byPlace.TryAdd(Opens(file), file);
        var read = ImmutableList.CreateBuilder<NamedFile>();
        foreach (var (start, close, named) in Blocks(text))
        {
            if (read.Count == 0) messageEnd = start;
            else if (start != end) messageEnd = null;
            words.Append(text.AsSpan(end, start - end));
            end = close;
            read.Add(byPlace.TryGetValue(named.Text, out var file) ? named with { Text = "", File = file } : named);
        }
        if (end != text.Length || messageEnd is { } cut && !text.AsSpan(cut).StartsWith("\n\n", StringComparison.Ordinal)) messageEnd = null;
        // What an earlier hand-back is told with is named in the words and is no material.
        if (files is { Count: > 0 })
        {
            var mentioned = KeptFile.NamedIn(text);
            read.AddRange(files.Where(f => !mentioned.Contains(f.Place)).Select(f => new NamedFile(f.Name, 1, "") { File = f }));
        }
        return (words.Append(text.AsSpan(end)).ToString(), read.ToImmutable());
    }

    /// <summary>The batch Daoris put after the words, only if the files account for the entire suffix in order.
    /// Leave prose, quoted or inline materials and incomplete lists exactly where they stand.</summary>
    public static (string Words, IReadOnlyList<NamedFile>? Batch) Separate(string text, IReadOnlyList<KeptFile>? files)
    {
        if (files is not { Count: > 0 } || !text.EndsWith(']')) return (text, null);
        List<NamedFile> batch = [];
        int first = -1, end = -1;
        foreach (var (start, close, named) in Blocks(text))
        {
            if (batch.Count == 0) first = start;
            else if (start != end) return (text, null);
            if (batch.Count >= files.Count || named.Name != files[batch.Count].Name || named.Text != Opens(files[batch.Count])
                || !text.AsSpan(start, close - start).SequenceEqual(named.Written())) return (text, null);
            batch.Add(named);
            end = close;
        }
        return end == text.Length && batch.Count == files.Count ? (text[..first], batch) : (text, null);
    }

    static IEnumerable<(int Start, int End, NamedFile File)> Blocks(string text)
    {
        for (var opening = Openings.Match(text); opening.Success;)
        {
            var name = opening.Groups["name"].Value;
            var (start, end) = (opening.Index + opening.Length, $"\n[End of material {name}]");
            var close = text.IndexOf(end, start, StringComparison.Ordinal);
            if (close < 0) yield break;
            yield return (opening.Index > 0 && text[opening.Index - 1] == '\n' ? opening.Index - 1 : opening.Index, close + end.Length,
                new(name, int.Parse(opening.Groups["revision"].Value, CultureInfo.InvariantCulture), text[start..close])
                    { From = opening.Groups["from"] is { Success: true } from ? from.Value : null });
            opening = Openings.Match(text, close + end.Length);
        }
    }
}
