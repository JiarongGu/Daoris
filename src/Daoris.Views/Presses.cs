using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>One vocabulary for the acts on a header and the requests sent by the window.
/// A retry may arrive after the act disappeared. The kernel owns its key.</summary>
public static class Presses
{
    internal static readonly (string Name, Verb Verb, string Kind)[] Session =
    [
        ("send", new Verb.Say(""), RuntimeService.Say),
        ("interrupt", new Verb.Interrupt(), RuntimeService.Interrupt),
        ("stop", new Verb.Stop(), RuntimeService.Stop),
        ("resume", new Verb.Resume(), RuntimeService.Resume),
    ];

    public static string? Field(this PressRequest press, string name) =>
        press.Payload is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static (Message? Request, PressReply? Error) Request(PressRequest press, DateTimeOffset deadline)
    {
        static (Message?, PressReply?) Reject(string key) => (null, PressReply.Denied(key));
        const string prefix = "session/";
        if (string.IsNullOrWhiteSpace(press.OperationId)) return Reject("views.invalid");
        var text = press.Field("text");
        var attrs = Attrs.None;
        string kind, subject;
        if (press.Row == "home" && press.Verb is "preview" or "start")
        {
            subject = "window";
            kind = press.Verb == "start" ? RuntimeService.Start : ConfigurationService.Explain;
            foreach (var name in new[] { "role", "workspace", "repository", "room" })
                if (press.Field(name)?.Trim() is { Length: > 0 } value) attrs = attrs.With(name, value);
            if (attrs["role"] is null) return Reject("views.needRole");
            if (attrs["repository"] is not null && attrs["room"] is not null) return Reject("views.oneScope");
            if (kind == RuntimeService.Start)
            {
                if (press.Field("folder")?.Trim() is not { Length: > 0 } folder) return Reject("views.needFolder");
                attrs = attrs.With("folder", folder);
            }
        }
        else if (press.Row.StartsWith(prefix, StringComparison.Ordinal) && press.Row.Length > prefix.Length
            && Session.FirstOrDefault(s => s.Name == press.Verb).Kind is { } verb)
        {
            subject = press.Row[prefix.Length..];
            kind = verb;
        }
        else return Reject("views.invalid");
        var writing = kind is RuntimeService.Start or RuntimeService.Say;
        if (writing && string.IsNullOrWhiteSpace(text)) return Reject("views.needText");
        return (new(kind, subject)
        {
            Key = press.OperationId, Request = true, Deadline = deadline, Attrs = attrs, Body = writing ? text! : "",
        }, null);
    }

    public static PressReply Reply(PressRequest press, Answer answer)
    {
        var reply = answer.Reply?.Message;
        if (reply?.Kind == ConfigurationService.Explained)
        {
            var given = Given.FromBody(reply.Body);
            var fields = JsonSerializer.Serialize(new
            {
                given.Harness, given.Doors, given.Env, given.Queues, given.Pinned, given.OnLimit, given.Next, given.Compaction,
            }, Messages.Json);
            var preview = new RolePreview(given.Cast, given.Origins!, fields,
                string.IsNullOrWhiteSpace(given.Cast.Provider) ? new("views.needProvider") : null);
            return new(Preview: preview, Sequence: answer.Seq,
                Refusal: given.Refusal is { } why ? new(new("views.denied"), why) : null);
        }
        if (reply?.Kind == RuntimeService.Started)
            return new(Session: reply.Subject, Sequence: answer.Seq, Outcome: new("views.started"));
        if (reply?.Kind == RuntimeService.CarriedOut)
            return new(Sequence: answer.Seq, Outcome: new($"views.done.{press.Verb}"));
        return new(Sequence: answer.Seq, Refusal: new(new("views.denied"), reply?.Text ?? answer.Reason ?? answer.Word));
    }
}
