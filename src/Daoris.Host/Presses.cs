using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Plugins;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>Translate between the window's wire messages and its bus calls.
/// A retry may arrive after the act disappeared. The kernel owns its key.</summary>
static class Presses
{
    /// <summary>The message a press sends. The same press always makes the same message, since a retry is told apart from another press under its key by
    /// comparing the two.</summary>
    public static (Message? Request, PressReply? Error) Request(PressRequest press, DateTimeOffset deadline)
    {
        // A file Daoris already keeps goes beside the words, whatever it is. A text goes with them.
        var (materials, unusable) = HandedFiles.Read(press);
        if (unusable is not null) return (null, PressReply.Denied("views.badFile", unusable));
        var files = KeptFile.Write(materials.Select(m => m.File).OfType<KeptFile>());
        static (Message?, PressReply?) Reject(string key) => (null, PressReply.Denied(key));
        const string prefix = "session/";
        var text = press.Field("text");
        var attrs = Attrs.None;
        (Message?, PressReply?) Send(string action, string body, string target = "window") => (new(action, target)
        {
            Key = press.OperationId, Request = true, Deadline = deadline, Attrs = attrs, Body = body,
        }, null);
        string kind, subject;
        if (press.Row == "home" && press.Verb is "open" or "requirements" or "record" ||
            press.Row.StartsWith("requirements/task/", StringComparison.Ordinal) && press.Verb == "requirements" ||
            press.Row.StartsWith("task/", StringComparison.Ordinal) && press.Row.Length > 5 &&
            (press.Verb is "claim" or "split" or "note" or "wait" or "record" or "retrospective" or "land" or "accept" or "abandon" or "learn" or "reassign"
                || Board.Steering.Contains(press.Verb)) ||
            // A conversation opened directly has no task. What the person settles there is recorded from it, and work handed out there comes back to it.
            press.Row.StartsWith(prefix, StringComparison.Ordinal) && press.Row.Length > prefix.Length && press.Verb is "learn" or "split")
        {
            var input = press.Verb is not ("land" or "accept" or "abandon") && press.Payload is { ValueKind: JsonValueKind.Object } fields
                ? fields.Deserialize<Dictionary<string, JsonElement>>()! : [];
            if (files is not null)
            {
                input["materials"] = JsonSerializer.SerializeToElement(materials.Select(object (m) => m.File is null ? new { name = m.Name, text = m.Text } : new { name = m.Name }));
                attrs = attrs.With(RuntimeProtocol.FilesAttr, files);
            }
            if (press.Row.StartsWith("task/", StringComparison.Ordinal)) input["task"] = JsonSerializer.SerializeToElement(press.Row[5..]);
            else if (press.Row.StartsWith(prefix, StringComparison.Ordinal)) input["session"] = JsonSerializer.SerializeToElement(press.Row[prefix.Length..]);
            // The person's start is this request's attribute, like the tree: no door field an agent's open could fill.
            if (press.Row == "home" && press.Verb == "open" && input.Remove("start", out var start) &&
                (start.ValueKind == JsonValueKind.True || start.ValueKind == JsonValueKind.String && start.ValueEquals("true")))
                attrs = attrs.With("start", "true");
            if (press.Verb == "abandon") input["status"] = JsonSerializer.SerializeToElement("abandoned");
            if (Board.Steering.Contains(press.Verb) || press.Verb is "land" or "accept" or "abandon" or "reassign")
                attrs = attrs.With("tree", press.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Send(RuntimeProtocol.Act(press.Verb == "abandon" ? "status" : press.Verb), JsonSerializer.Serialize(input));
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
            return Send(kind, body);
        }
        if (press.Row == "plugins" && press.Verb is "look" or "install" or "refresh" or "remove")
        {
            var id = press.Field("id");
            if (press.Verb is "refresh" or "remove")
                return id is { Length: > 0 } ? Send(press.Verb == "refresh" ? PluginService.Refresh : PluginService.Remove, "{}", id) : Reject("views.invalid");
            if (press.Field("folder") is not { Length: > 0 } source || press.Verb == "install" && id is not { Length: > 0 }) return Reject("views.invalid");
            return Send(press.Verb == "look" ? PluginService.Look : PluginService.Install, JsonSerializer.Serialize(new { folder = source, id }));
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
            return Send(refresh ? MapProtocol.Refresh : MapProtocol.Correct, body);
        }
        // An agent asked for a hand from Settings begins as any other does. The press has a row of its own, so neither page answers for the other's.
        if (press.Row == "home" && press.Verb is "preview" or "start" || press is { Row: "settings", Verb: "start" })
        {
            subject = "window";
            kind = press.Verb == "start" ? RuntimeProtocol.Start : ConfigurationService.Explain;
            foreach (var name in new[] { "role", "workspace", "repository", "room", "companion" })
                if (press.Field(name)?.Trim() is { Length: > 0 } value) attrs = attrs.With(name, value);
            if (attrs["role"] is null) return Reject("views.needRole");
            if (attrs["repository"] is not null && attrs["room"] is not null) return Reject("views.oneScope");
            if (kind == RuntimeProtocol.Start)
            {
                // The picker already returns Hal's spelling. A direct Start can use the system separator. With no folder the conversation gets one of
                // its own, but a project named without its folder would leave the agent beside the project it was told of. One asked from Settings
                // writes nothing there: it goes by the project's settings and leaves its folder to whoever works in it.
                if (press.Field("folder")?.Trim() is { Length: > 0 } folder) attrs = attrs.With("folder", folder);
                else if (press.Row == "home" && attrs["repository"] is not null) return Reject("views.needFolder");
                if (!Named(press, "others", RuntimeProtocol.OthersAttr, ref attrs)) return Reject("views.needRole");
                // Somebody the person had in another conversation. Only the way back there goes along (note 167).
                if (press.Field("met") is { } met && met.StartsWith(prefix, StringComparison.Ordinal)) attrs = attrs.With("from", met[prefix.Length..]).With("alone", "true");
            }
        }
        else if (press.Row.StartsWith(prefix, StringComparison.Ordinal) && press.Row.Length > prefix.Length && press.Verb == "branch")
        {
            // A start of its own, from a line of the conversation it was pressed on.
            (subject, kind) = ("window", RuntimeProtocol.Start);
            if (press.Value("at") is not { ValueKind: JsonValueKind.Number } line || !line.TryGetInt32(out var at)) return Reject("views.invalid");
            attrs = attrs.With("from", press.Row[prefix.Length..]).With("at", at.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (press.Value("instead") is { ValueKind: JsonValueKind.True }) attrs = attrs.With("instead", "true");
            foreach (var name in new[] { "role", "workspace", "repository", "room", "folder", "provider", "model", "effort", "account" })
                if (press.Field(name)?.Trim() is { Length: > 0 } value) attrs = attrs.With(name, value);
        }
        else if (press.Row.StartsWith(prefix, StringComparison.Ordinal) && press.Row.Length > prefix.Length
            && SessionActs.Kind(press.Verb) is { } verb)
        {
            subject = press.Row[prefix.Length..];
            kind = verb;
            if (verb == RuntimeProtocol.Say)
            {
                // Whom of a chat the words are for, and who joins with them (note 152). Without either they go to the one conversation, as ever.
                if (press.Value(RuntimeProtocol.ToAttr) is { ValueKind: JsonValueKind.Array } to)
                    attrs = attrs.With(RuntimeProtocol.ToAttr, Value.List(to.Deserialize<string[]>()!.Select(id => id.StartsWith(prefix, StringComparison.Ordinal) ? id[prefix.Length..] : id)));
                if (!Named(press, "bring", RuntimeProtocol.BringAttr, ref attrs)) return Reject("views.needRole");
            }
            if (verb == RuntimeProtocol.Move && Target(press, ref attrs) is { } unread) return (null, PressReply.Denied("views.invalid", unread));
            if (SessionActs.OnQueue(press.Verb))
            {
                if (press.Number(RuntimeProtocol.EntryAttr) is not { } entry) return Reject("views.invalid");
                attrs = attrs.With(RuntimeProtocol.EntryAttr, entry);
            }
        }
        else return Reject("views.invalid");
        var writing = kind is RuntimeProtocol.Start or RuntimeProtocol.Say;
        if (writing)
        {
            text += Material.Render(materials.Where(m => m.File is null));
            if (files is not null) attrs = attrs.With(RuntimeProtocol.FilesAttr, files);
            // A file alone says enough. The agent reads its name and place under the empty words.
            if (string.IsNullOrWhiteSpace(text) && files is null) return Reject("views.needText");
        }
        if (kind == RuntimeProtocol.Revise)
        {
            writing = true;
            if (string.IsNullOrWhiteSpace(text)) return Reject("views.needText");
        }
        return Send(kind, writing ? text ?? "" : "", subject);
    }

    static readonly string[] castFields = ["provider", "model", "effort", "account"];

    // What cannot be read of the cast a move names, or none. A program may have its own default model. The same fitness check as a first start
    // decides that. Only an empty selection asks for the role's order, so a field nobody reads is told: dropped, it would hand the work to a model
    // the person did not name and answer as if it were theirs.
    static string? Target(PressRequest press, ref Attrs attrs)
    {
        if (press.Payload is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null) }) return "a move takes named fields";
        if (press.Payload is { ValueKind: JsonValueKind.Object } body)
            foreach (var field in body.EnumerateObject())
                if (!castFields.Contains(field.Name)) return $"a move has no field {field.Name}, only {string.Join(", ", castFields)}";
        foreach (var name in castFields)
            if (press.Value(name) is not null and not { ValueKind: JsonValueKind.String or JsonValueKind.Null }) return $"{name} is not text";
            else if (press.Field(name)?.Trim() is { Length: > 0 } value) attrs = attrs.With(name, value);
        return ConfigurationService.RequestedCast(new("", "") { Attrs = attrs }) is null or { Provider: not null } ? null
            : "a model, an effort or an account needs its provider";
    }

    // Companions named beside the words, each in a role. The list goes on in the order it was given.
    static bool Named(PressRequest press, string field, string attr, ref Attrs attrs)
    {
        if (press.Value(field) is not { ValueKind: JsonValueKind.Array } list || list.GetArrayLength() == 0) return true;
        var called = list.Deserialize<Called[]>(Messages.Json)!;
        if (called.Any(c => string.IsNullOrWhiteSpace(c.Role))) return false;
        attrs = attrs.With(attr, JsonSerializer.Serialize(called, JsonSerializerOptions.Web));
        return true;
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
            var preview = RolePreview.From(given);
            // A cast nothing here can run has no account ready either. What it needs says more than that refusal.
            return new(Preview: preview, Refusal: preview.Missing is null && given.Refusal is { } why ? new(new("views.denied"), why) : null);
        },
        [RuntimeProtocol.Started] = (message, _) => message.Attrs[RuntimeProtocol.BringAttr] is not null
            ? Partly(message) with { Session = message.Subject }
            : new(Session: message.Subject, Outcome: new("views.started")),
        [RuntimeProtocol.Queued] = (_, _) => new(Outcome: new("views.done.send")),
        [RuntimeProtocol.CarriedOut] = (_, verb) => new(Outcome: new($"views.done.{verb}")),
        [RuntimeProtocol.Done] = (message, verb) => verb switch
        {
            "requirements" => new(Inherited: JsonSerializer.Deserialize<InheritedChecks>(message.Text!, Messages.Json)),
            "open" or "claim" or "retrospective" => TaskResult(message, verb),
            "record" => new(History: BoardPage.Read(message.Text!)),
            "abandon" => new(Outcome: new("tasks.done.abandon")),
            _ => new(Outcome: new(Team.Doors.ContainsKey(verb) ? $"tasks.done.{verb}" : $"map.done.{verb}")),
        },
        [RuntimeProtocol.Refused] = (message, verb) => message.Attrs["work"] is Value.Text code
            // Where work cannot go is said in Work's own words: which place, which earlier part, or what a new project still needs.
            ? code.V is "delegates" or "unmoved" or "stopping" ? PressReply.Denied("views.denied", message.Text) : PressReply.Denied($"tasks.{code.V}")
            : message.Attrs["settling"] is Value.Text root
            ? new(Refusal: new(new("views.folderSettling", new Dictionary<string, string> { ["session"] = root.V })))
            : message.Attrs["holder"] is Value.Text holder
            ? new(Refusal: new(new("views.folderHeld", new Dictionary<string, string> { ["session"] = holder.V })))
            : message.Attrs["move"] is Value.Text move
            ? new(Refusal: new(new(move.V == "none" ? "views.moveNone" : "views.moveUnavailable"),
                move.V == "none" ? null : message.Text))
            : message.Attrs["compact"] is Value.Text ? new(Refusal: new(new("views.compact.nothing")))
            : message.Attrs["unfit"] is Value.Text unfit
            ? new(Refusal: new(Words.Needs(JsonSerializer.Deserialize<Unfit>(unfit.V, Messages.Json)!)))
            : message.Attrs[RuntimeProtocol.ToAttr] is not null || message.Attrs[RuntimeProtocol.BringAttr] is not null ? Partly(message)
            : SessionActs.OnQueue(verb) ? new(Refusal: new(new("views.queueTaken")))
            : new(Refusal: new(new(verb switch { "send" => "views.messageRefused", "move" => "views.moveRefused", _ => "views.denied" }), message.Text)),
    };

    // The others of the chat have the words. Those named here can be sent them again.
    static PressReply Partly(Message message)
    {
        var left = message.Attrs[RuntimeProtocol.ToAttr] is Value.Texts to ? to.V.Select(id => $"session/{id}") : [];
        var absent = message.Attrs[RuntimeProtocol.BringAttr] is Value.Text bring ? JsonSerializer.Deserialize<Called[]>(bring.V, Messages.Json)! : [];
        return new(Refusal: new(new("views.partlySent"), message.Text)) { Missed = [.. left, .. absent.Where(c => c.Companion is not null).Select(c => $"companion/{c.Companion}")] };
    }

    static PressReply TaskResult(Message message, string verb)
    {
        var task = JsonElement.Parse(message.Text!);
        return new(Outcome: new($"tasks.done.{verb}"), TaskId: task.GetProperty("id").GetString(),
            Session: task.GetProperty("holder").GetString());
    }

    // A plugin answers a look with what the folder holds, and any change with the plugin it changed.
    static PressReply Plugin(PressRequest press, Message done) => press.Verb == "look" ? new(Packages: PluginPackage.Read(done.Text!))
        : new(Outcome: new($"plugins.done.{press.Verb}", new Dictionary<string, string> { ["name"] = done.Text! }));

    public static PressReply Reply(PressRequest press, Answer answer) =>
        press.Row == "plugins" && answer.Reply?.Message is { Kind: RuntimeProtocol.Done } done ? Plugin(press, done) with { Sequence = answer.Seq }
        : answer.Reply?.Message is { } message && replies.TryGetValue(message.Kind, out var read)
            ? read(message, press.Verb) with { Sequence = answer.Seq }
            : new(Sequence: answer.Seq, Refusal: new(new("views.denied"), answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word));
}
