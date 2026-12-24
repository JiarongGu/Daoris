using System.Text.Encodings.Web;
using System.Text.Json;
using Daoris.Views;

namespace Daoris.Host;

sealed class ConsoleLayout(Catalogue catalogue)
{
    internal Catalogue Language => catalogue;
    readonly JsonSerializerOptions detail = new(Messages.Json)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new Catalogue.Translation(catalogue) },
    };

    string Detail(object value) => JsonSerializer.Serialize(value, detail);
    static string Join(params string?[] parts) => string.Join("  ", parts.Where(s => !string.IsNullOrEmpty(s)));

    // What an act was about, or what a stretch of work folds away.
    string? Did(Row row) => row.Did is { } did
        ? Join(did.Tool, did.Path is null ? null : did.Path + (did.Line is { } line ? $":{line}" : null), did.To is null ? null : $"→ {did.To}", did.Code,
            did.Within, did.Child is null ? null : $"session/{did.Child}", row.Delta is { } delta ? $"+{delta.Added} -{delta.Removed}" : null, did.Excerpt)
        : row.Counts is { } counts ? string.Join(", ", counts.Append(row.Trouble).OfType<Words>().Select(catalogue.Say)) : null;

    IEnumerable<string> Rows(IEnumerable<Row> rows)
    {
        foreach (var row in rows)
        {
            yield return Join(row.Id, $"@{row.Task?.Revision ?? row.Navigation?.Position ?? row.Version}", row.Step is { } step ? catalogue.Say(step.Who) : null,
                catalogue.Say(row.Words), row.Text, row.Question ?? row.Latest, row.Step?.Target, Did(row),
                row.State is { } state ? catalogue.Say(state) : null, row.Detail is { } why ? catalogue.Say(why) : null, row.Quiet?.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                row.Task?.Hold is { } hold ? catalogue.Say(hold) : null,
                row.Terminal?.Operation, row.Acts.Count == 0 ? null : $"[{string.Join(' ', row.Acts)}]");
            if (row.Navigation is { Marked: { } mark } nav)
                yield return $$"""  press {{row.Id}} seen @{{nav.Position}} {"mark":{{mark}}}""";
            if (row.Receipt is { } receipt) yield return Detail(receipt);
            if (row.Machine is { } load) yield return Detail(load);
            // The window's lesson list, newest first. An entry in force says how to replace or withdraw it.
            foreach (var lesson in row.Task?.Lessons ?? [])
                yield return Join($"  lesson/{lesson.Id}", catalogue.Say(lesson.State), catalogue.Say(lesson.Audience), lesson.Role,
                    lesson.Text.Length == 0 ? null : $"\"{lesson.Text}\"", lesson.Why.Length == 0 ? null : $"({lesson.Why})", catalogue.Say(lesson.Author), lesson.Source,
                    lesson.At.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    lesson.Replaces is { } old ? $"→ lesson/{old}" : null,
                    lesson.Sessions.Count == 0 ? null : $"{catalogue["views.lesson.used"]} {string.Join(' ', lesson.Sessions)}",
                    lesson.State.Key == "views.lesson.inForce" ? $$"""[press {{row.Id}} learn {"replaces":"{{lesson.Id}}","text":…}]""" : null);
            foreach (var provider in row.Providers ?? [])
            {
                if (provider.Accounts.Count == 0) yield return Join("  " + provider.Provider, catalogue["accounts.empty"]);
                foreach (var account in provider.Accounts)
                {
                    var phase = JsonNamingPolicy.CamelCase.ConvertName(account.Phase.ToString());
                    yield return Join("  " + provider.Provider, account.Name, catalogue["accounts." + phase],
                        account.Identity, account.Operation, account.Problem is { } problem ? catalogue.Say(problem) : null);
                    if (account.Prompt is { } prompt) yield return Detail(prompt);
                }
            }
        }
    }

    IEnumerable<string> Status(WindowStatus status)
    {
        yield return Join($"[{status.Stream}.{status.Revision}]", catalogue[status.Ready ? "console.ready" : "views.replaying"], status.Restart?.Text);
        foreach (var ask in status.Asks)
        {
            yield return Join($"ask/{ask.Seq}", $"@{ask.Version}", catalogue.Say(ask.Action), ask.Session, ask.Role,
                string.Join(' ', ask.Doors), ask.Input, ask.Deadline?.ToString("O"));
            foreach (var choice in ask.Choices)
                yield return Join("  " + catalogue.Say(choice), $"press ask/{ask.Seq} answer @{ask.Version} answer={choice.Key}",
                    choice.Args?.GetValueOrDefault("scope") is { } scope ? $"scope=\"{scope}\"" : null);
        }
    }

    string Result(PressReply result, string? id)
    {
        var heading = Join(id is null ? null : $"#{id}", result.Sequence is { } seq ? $"[{seq}]" : null,
            result.Outcome is { } outcome ? catalogue.Say(outcome) : null, result.Folder,
            result.TaskId is { } task ? $"task/{task}" : null, result.Session is { } session ? $"session/{session}" : null,
            result.Refusal is { } refusal ? Join(catalogue.Say(refusal.Words), refusal.Text) : null,
            result.Retryable ? catalogue["console.retry"] : null);
        // Keep the full structured answer to a query, even when a refusal also
        // has an explanation (for example a preview with an unavailable cast).
        var body = JsonSerializer.SerializeToNode(catalogue.Translate(result), detail)!.AsObject();
        foreach (var field in new[] { "sequence", "outcome", "taskId", "session", "folder", "refusal", "retryable" })
            body.Remove(field);
        return body.Count == 0 ? heading : $"{heading}\n{body.ToJsonString(detail)}";
    }

    internal string Print(string name, object data, string? id) => data switch
    {
        Words words => catalogue.Say(words),
        WindowStatus status => string.Join('\n', Status(status)),
        OpenReply { Snapshot: { } snapshot } open when name != "evidence" =>
            string.Join('\n', [.. Status(open.Status), $"{snapshot.Place} · {snapshot.Seq}", .. Rows(snapshot.Rows)]),
        WindowChange update => string.Join('\n', [$"[{update.Stream}] · {update.Change.Seq}", .. Rows(update.Change.Upsert),
            .. update.Change.Remove.Select(id => $"- {id}")]),
        PressReply result => Result(result, id),
        _ => Detail(data),
    };
}
