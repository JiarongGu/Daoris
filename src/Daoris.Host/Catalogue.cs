using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The native dialog and the console start in the system language.
/// Translate typed Words and casting diagnostics. Leave names and authored text alone.</summary>
public sealed class Catalogue
{
    readonly Dictionary<string, string> text;
    readonly JsonSerializerOptions detail = new(Messages.Json)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public Catalogue(string? language = null)
    {
        language ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh-Hans" : "en";
        using var resource = typeof(Catalogue).Assembly.GetManifestResourceStream($"catalogue.{language}.json");
        text = JsonSerializer.Deserialize<Dictionary<string, string>>(resource!)!;
        detail.Converters.Add(new Translation(this));
    }

    internal string this[string key] => text.GetValueOrDefault(key, key);

    public string Describe(Exception failure) => failure switch
    {
        Runtime.RuntimeService.RestartRequired restart => WindowFeed.Describe(restart),
        Kernel.EarlierBuildException => this["views.earlierHome"],
        _ => failure.Message,
    };

    string Say(Words words) => words.Args is null ? this[words.Key] :
        Regex.Replace(this[words.Key], @"\{(\w+)\}", match => words.Args.GetValueOrDefault(match.Groups[1].Value, match.Value));

    sealed class Translation(Catalogue words) : JsonConverter<Words>
    {
        public override Words Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, Words value, JsonSerializerOptions options) => writer.WriteStringValue(words.Say(value));
    }

    string Detail(object value) => JsonSerializer.Serialize(value, detail);
    static string Join(params string?[] parts) => string.Join("  ", parts.Where(s => !string.IsNullOrEmpty(s)));

    IEnumerable<string> Rows(IEnumerable<Row> rows)
    {
        foreach (var row in rows)
        {
            yield return Join(row.Id, $"@{row.Task?.Revision ?? row.Navigation?.Position ?? row.Version}", Say(row.Words), row.Text, row.Latest,
                row.State is { } state ? Say(state) : null, row.Detail is { } why ? Say(why) : null,
                row.Terminal?.Operation, row.Acts.Count == 0 ? null : $"[{string.Join(' ', row.Acts)}]");
            if (row.Navigation is { Marked: { } mark } nav)
                yield return $$"""  press {{row.Id}} seen @{{nav.Position}} {"mark":{{mark}}}""";
            if (row.Receipt is { } receipt) yield return Detail(receipt);
            foreach (var provider in row.Providers ?? [])
            {
                if (provider.Accounts.Count == 0) yield return Join("  " + provider.Provider, this["accounts.empty"]);
                foreach (var account in provider.Accounts)
                {
                    var phase = JsonNamingPolicy.CamelCase.ConvertName(account.Phase.ToString());
                    yield return Join("  " + provider.Provider, account.Name, this["accounts." + phase],
                        account.Identity, account.Operation, account.Problem is { } problem ? Say(problem) : null);
                    if (account.Prompt is { } prompt) yield return Detail(prompt);
                }
            }
        }
    }

    IEnumerable<string> Status(WindowStatus status)
    {
        yield return Join($"[{status.Stream}.{status.Revision}]", this[status.Ready ? "console.ready" : "views.replaying"], status.Restart?.Text);
        foreach (var ask in status.Asks)
        {
            yield return Join($"ask/{ask.Seq}", $"@{ask.Version}", Say(ask.Action), ask.Session, ask.Role,
                string.Join(' ', ask.Doors), ask.Input, ask.Deadline?.ToString("O"));
            foreach (var choice in ask.Choices)
                yield return Join("  " + Say(choice), $"press ask/{ask.Seq} answer @{ask.Version} answer={choice.Key}",
                    choice.Args?.GetValueOrDefault("scope") is { } scope ? $"scope=\"{scope}\"" : null);
        }
    }

    string Result(PressReply result, string? id)
    {
        var heading = Join(id is null ? null : $"#{id}", result.Sequence is { } seq ? $"[{seq}]" : null,
            result.Outcome is { } outcome ? Say(outcome) : null, result.Folder,
            result.TaskId is { } task ? $"task/{task}" : null, result.Session is { } session ? $"session/{session}" : null,
            result.Refusal is { } refusal ? Join(Say(refusal.Words), refusal.Text) : null,
            result.Retryable ? this["console.retry"] : null);
        // Keep the full structured answer to a query, even when a refusal also
        // has an explanation (for example a preview with an unavailable cast).
        string? Translate(string? key) => key is null ? null : this[key];
        if (result.Casting is { } casts)
            result = result with { Casting = [.. casts.Select(cast => cast with
            {
                Problem = Translate(cast.Problem), SaveProblem = Translate(cast.SaveProblem),
                Models = [.. cast.Models.Select(model => model with { Unavailable = Translate(model.Unavailable) })],
            })] };
        var body = JsonSerializer.SerializeToNode(result, detail)!.AsObject();
        foreach (var field in new[] { "sequence", "outcome", "taskId", "session", "folder", "refusal", "retryable" })
            body.Remove(field);
        return body.Count == 0 ? heading : $"{heading}\n{body.ToJsonString(detail)}";
    }

    internal string Print(string name, object data, string? id) => data switch
    {
        Words words => Say(words),
        WindowStatus status => string.Join('\n', Status(status)),
        OpenReply { Snapshot: { } snapshot } open when name != "evidence" =>
            string.Join('\n', [.. Status(open.Status), $"{snapshot.Place} · {snapshot.Seq}", .. Rows(snapshot.Rows)]),
        WindowChange update => string.Join('\n', [$"[{update.Stream}] · {update.Change.Seq}", .. Rows(update.Change.Upsert),
            .. update.Change.Remove.Select(gone => $"- {gone.Id} @{gone.Version}")]),
        PressReply result => Result(result, id),
        _ => Detail(data),
    };
}
