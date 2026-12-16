using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Daoris.Captures;

abstract class Scrub(string work, string home, Func<string, bool> privateName)
{
    static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, NewLine = "\n", DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    protected abstract bool Known(string key);
    protected abstract void Redact(JsonObject frame, Line line);
    protected virtual RecordedEffect CleanEffect(RecordedEffect effect) => effect;
    readonly SortedSet<string> dropped = new(StringComparer.Ordinal);

    public (CaptureSet Data, string Json) Clean(CaptureSet raw)
    {
        dropped.Clear();
        var runs = raw.Runs.Select(tape => tape with
        {
            Cli = Identifier(tape.Cli, "Cli"),
            Lines = [.. tape.Lines.Select(CleanLine)],
            Effects = [.. tape.Effects.Select(CleanEffect)]
        }).ToArray();
        var clean = raw with
        {
            Runs = runs,
            Report = dropped.Count == 0 ? raw.Report : [.. raw.Report, "Dropped fields " + string.Join(", ", dropped)]
        };
        var json = JsonSerializer.Serialize(clean, Format) + "\n";
        Scan(JsonNode.Parse(json), "Capture");
        Check(json, "Capture JSON");
        return (clean, json);
    }

    Line CleanLine(Line line)
    {
        if (line.Side == Side.Exit) return line;
        if (line.Side == Side.Error) return line with { Wire = "[diagnostic]" };
        JsonNode? node;
        try { node = JsonNode.Parse(line.Wire); }
        catch (JsonException) { node = null; }
        if (node is not JsonObject frame)
        {
            NoteDropped(node);
            return line with { Wire = "[malformed]" };
        }
        Redact(frame, line);
        Scan(frame, line.Source);
        return line with { Wire = frame.ToJsonString() };
    }

    protected void NoteDropped(JsonNode? node, string? key = null)
    {
        if (key != null)
            dropped.Add(Known(key) || key is "account" or "displayName" or "email" or "user_name" or "account_id"
                or "accessToken" or "commands" or "capabilities" or "clientInfo" or "version" ? key : "[unknown]");
        if (node is JsonObject obj)
            foreach (var (name, value) in obj) NoteDropped(value, name);
        else if (node is JsonArray array)
            foreach (var item in array) NoteDropped(item);
    }

    protected static string Evidence(string text)
    {
        foreach (var word in new[] { ProbeStep.Reason, ProbeStep.Answer, "amber", "violet" })
            if (text.Contains(word, StringComparison.Ordinal)) return word;
        return "[redacted]";
    }

    protected string Place(string text)
    {
        var path = text.Replace('\\', '/');
        if (path.Equals(home, StringComparison.OrdinalIgnoreCase)) return "$home";
        if (path.Equals(work, StringComparison.OrdinalIgnoreCase)) return "$work";
        var name = path.Split('/').Last();
        if (name is "written.txt" or "denied.txt" or "ran.txt" or "blocked.txt" or "sandbox.txt")
        {
            if (name == path) return name;
            if (path == work + "/" + name) return "$work/" + name;
        }
        return "[path]";
    }

    public string Identifier(string text, string field)
    {
        if (!Regex.IsMatch(text, @"\A[a-zA-Z0-9_<>:.\[\]+-]*\z") || Regex.IsMatch(text, @"^(sk-|gh[pous]_|github_pat_|glpat-|eyJ)", RegexOptions.IgnoreCase))
            throw new InvalidDataException($"Unsafe identifier in {field}.");
        Check(text, field);
        return text;
    }

    void Scan(JsonNode? node, string field)
    {
        if (node is JsonObject obj)
            foreach (var (name, value) in obj) Scan(value, field + "." + name);
        else if (node is JsonArray array)
            foreach (var (i, item) in array.Index()) Scan(item, $"{field}[{i}]");
        else if (node != null) Check(node.ToString(), field);
    }

    void Check(string text, string field)
    {
        if (privateName(text)) throw new InvalidDataException($"Private name in {field}. No recording written.");
    }
}
