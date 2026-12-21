using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>Translate between the window's wire messages and its bus calls.
/// A retry may arrive after the act disappeared. The kernel owns its key.</summary>
static class Presses
{
    public static (Message? Request, PressReply? Error) Request(PressRequest press, DateTimeOffset deadline)
    {
        static (Message?, PressReply?) Reject(string key) => (null, PressReply.Denied(key));
        const string prefix = "session/";
        var text = press.Field("text");
        var attrs = Attrs.None;
        string kind, subject;
        if (press.Row == "home" && press.Verb is "open" or "requirements" or "record" ||
            press.Row.StartsWith("requirements/task/", StringComparison.Ordinal) && press.Verb == "requirements" ||
            press.Row.StartsWith("task/", StringComparison.Ordinal) && press.Row.Length > 5 &&
            (press.Verb is "claim" or "split" or "note" or "wait" or "record" or "retrospective" or "land" or "abandon" or "learn"
                || Board.Steering.Contains(press.Verb)))
        {
            var input = press.Verb is not ("land" or "abandon") && press.Payload is { ValueKind: JsonValueKind.Object } fields
                ? fields.Deserialize<Dictionary<string, JsonElement>>()! : [];
            if (press.Row.StartsWith("task/", StringComparison.Ordinal)) input["task"] = JsonSerializer.SerializeToElement(press.Row[5..]);
            // The person's start is this request's attribute, like the tree: no door field an agent's open could fill.
            if (press.Row == "home" && press.Verb == "open" && input.Remove("start", out var start) &&
                (start.ValueKind == JsonValueKind.True || start.ValueKind == JsonValueKind.String && start.ValueEquals("true")))
                attrs = attrs.With("start", "true");
            if (press.Verb == "abandon") input["status"] = JsonSerializer.SerializeToElement("abandoned");
            if (Board.Steering.Contains(press.Verb) || press.Verb is "land" or "abandon")
                attrs = attrs.With("tree", press.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return (new(RuntimeProtocol.Act(press.Verb == "abandon" ? "status" : press.Verb), "window")
            {
                Key = press.OperationId, Request = true, Deadline = deadline, Attrs = attrs, Body = JsonSerializer.Serialize(input),
            }, null);
        }
        if (press.Row == "settings" && press.Verb is "read" or "write")
        {
            var body = "";
            kind = ConfigurationService.ReadScope;
            if (press.Verb == "write")
            {
                if (press.Field("scope") is not { } scope || press.Field("replaces") is not { } replaces ||
                    press.Field("revision") is not { Length: > 0 } revision) return Reject("views.invalid");
                kind = ConfigurationService.Write;
                attrs = attrs.With("scope", scope).With("replaces", replaces).With("revision", revision).With("editor", "settings");
                try { body = SettingsEdit.Replacement(press); }
                catch (JsonException e) { return (null, PressReply.Denied("settings.invalidJson", e.Message)); }
            }
            else foreach (var field in new[] { "scope", "scopeKind", "name", "workspace", "permissionRole", "requestKind" })
                if (press.Field(field) is { } value) attrs = attrs.With(field, value);
            return (new(kind, "window")
                { Key = press.OperationId, Request = true, Deadline = deadline, Attrs = attrs, Body = body }, null);
        }
        if (press.Row.StartsWith("map/", StringComparison.Ordinal) && press.Verb is "refresh" or "add" or "pin" or "reject" or "restore")
        {
            var repository = press.Field("repository");
            var refresh = press.Verb == "refresh";
            var body = refresh ? JsonSerializer.Serialize(new { repository }) : JsonSerializer.Serialize(new
            {
                repository, action = press.Verb, provider = press.Field("provider"), kind = press.Field("kind"),
                key = press.Field("key"), reason = press.Field("reason"),
            });
            return (new(refresh ? MapService.Refresh : MapService.Correct, "window")
                { Key = press.OperationId, Request = true, Deadline = deadline, Body = body }, null);
        }
        if (press.Row == "home" && press.Verb is "preview" or "start")
        {
            subject = "window";
            kind = press.Verb == "start" ? RuntimeProtocol.Start : ConfigurationService.Explain;
            foreach (var name in new[] { "role", "workspace", "repository", "room" })
                if (press.Field(name)?.Trim() is { Length: > 0 } value) attrs = attrs.With(name, value);
            if (attrs["role"] is null) return Reject("views.needRole");
            if (attrs["repository"] is not null && attrs["room"] is not null) return Reject("views.oneScope");
            if (kind == RuntimeProtocol.Start)
            {
                if (press.Field("folder")?.Trim() is not { Length: > 0 } folder) return Reject("views.needFolder");
                // The picker already returns Hal's spelling. A direct Start can use the system separator.
                attrs = attrs.With("folder", folder.Replace(Path.DirectorySeparatorChar, '/'));
            }
        }
        else if (press.Row.StartsWith(prefix, StringComparison.Ordinal) && press.Row.Length > prefix.Length
            && SessionActs.Kind(press.Verb) is { } verb)
        {
            subject = press.Row[prefix.Length..];
            kind = verb;
        }
        else return Reject("views.invalid");
        var writing = kind is RuntimeProtocol.Start or RuntimeProtocol.Say;
        if (writing && string.IsNullOrWhiteSpace(text)) return Reject("views.needText");
        return (new(kind, subject)
        {
            Key = press.OperationId, Request = true, Deadline = deadline, Attrs = attrs, Body = writing ? text! : "",
        }, null);
    }

    static readonly Dictionary<string, Func<Message, string, PressReply>> replies = new()
    {
        [ConfigurationService.ScopeRead] = (message, _) => new(Settings: SettingsView.Read(message.Body)),
        [ConfigurationService.Refused] = (message, _) => message.Attrs["currentRevision"] is Value.Text current
            ? PressReply.Denied("permissions.changed", current.V) : PressReply.Denied("views.denied", message.Text),
        [ConfigurationService.Written] = (message, _) =>
        {
            var active = JsonElement.Parse(message.Body).GetProperty("inForce").GetBoolean();
            return new(InForce: active, Outcome: new(active ? "settings.saved" : "settings.diskOnly"));
        },
        [ConfigurationService.Explained] = (message, _) =>
        {
            var given = Given.FromBody(message.Body);
            return new(Preview: RolePreview.From(given), Refusal: given.Refusal is { } why ? new(new("views.denied"), why) : null);
        },
        [RuntimeProtocol.Started] = (message, _) => new(Session: message.Subject, Outcome: new("views.started")),
        [RuntimeProtocol.CarriedOut] = (_, verb) => new(Outcome: new($"views.done.{verb}")),
        [RuntimeProtocol.Done] = (message, verb) => verb switch
        {
            "requirements" => new(Inherited: JsonSerializer.Deserialize<InheritedChecks>(message.Text!, Messages.Json)),
            "open" or "claim" or "retrospective" => TaskResult(message, verb),
            "record" => new(History: BoardPage.Read(message.Text!)),
            "abandon" => new(Outcome: new("tasks.done.abandon")),
            _ => new(Outcome: new(WorkService.Doors.ContainsKey(verb) ? $"tasks.done.{verb}" : $"map.done.{verb}")),
        },
        [RuntimeProtocol.Refused] = (message, verb) => message.Attrs["work"] is Value.Text code
            ? PressReply.Denied($"tasks.{code.V}")
            : message.Attrs["settling"] is Value.Text root
            ? new(Refusal: new(new("views.folderSettling", new Dictionary<string, string> { ["session"] = root.V })))
            : message.Attrs["holder"] is Value.Text holder
            ? new(Refusal: new(new("views.folderHeld", new Dictionary<string, string> { ["session"] = holder.V })))
            : message.Attrs["move"] is Value.Text move
            ? new(Refusal: new(new(move.V == "none" ? "views.moveNone" : "views.moveUnavailable"),
                move.V == "none" ? null : message.Text))
            : new(Refusal: new(new(verb switch { "send" => "views.messageRefused", "move" => "views.moveRefused", _ => "views.denied" }), message.Text)),
    };

    static PressReply TaskResult(Message message, string verb)
    {
        var task = JsonElement.Parse(message.Text!);
        return new(Outcome: new($"tasks.done.{verb}"), TaskId: task.GetProperty("id").GetString(),
            Session: task.GetProperty("holder").GetString());
    }

    public static PressReply Reply(PressRequest press, Answer answer) =>
        answer.Reply?.Message is { } message && replies.TryGetValue(message.Kind, out var read)
            ? read(message, press.Verb) with { Sequence = answer.Seq }
            : new(Sequence: answer.Seq, Refusal: new(new("views.denied"), answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word));
}
