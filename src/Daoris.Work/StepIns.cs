using Daoris.Kernel;
using static Daoris.Work.WorkService;

namespace Daoris.Work;

/// <summary>A change a person's seat made to a task, with the cause the board showed (note 56 L).
/// The verb is the press, the cause is read from the task as it stood before the fact, never typed.</summary>
public sealed record StepIn(string Verb, string Cause, string? Text = null)
{
    internal const string DeliveryAuthor = "service:delivery";

    /// <summary>The step-in a fact is, or null when no seat made it. Only a root window-service request
    /// carries a seat, so a session's or a service's change is never read here.</summary>
    internal static StepIn? Read(Message fact, BoardItem? before, Note? note, BoardItem task, string? seat)
    {
        if (seat is null) return null;
        var verb = fact.Kind switch
        {
            Opened => task.Retrospective is not null ? "retrospective" : task.Parent is not null ? "split" : "open",
            Noted => note?.Action ?? "note",
            // Only the person's claim has no text; a retrospective's own staffing fact is the same press as its opening.
            Staffing when fact.Text is null => "claim",
            Checking => "land",
            Waiting => "wait",
            Changed or Returning when fact.Body == "abandoned" => "abandon",
            _ => null,
        };
        if (verb is null) return null;
        var status = before?.Status;
        return verb switch
        {
            "redirect" => new(verb, "direction", note?.Text),
            "open" or "retrospective" => new(verb, "request"),
            _ when status == "person" => new(verb, "person", before!.Notes.FirstOrDefault(n => n.Author == DeliveryAuthor)?.Text),
            "claim" when status == "ready" => new(verb, "unstaffed"),
            "claim" or "land" when status == "readyToLand" => new(verb, "readyToLand", before!.Pin?.Hold),
            "resume" => new(verb, "paused"),
            "note" => new(verb, "words", note?.Text),
            _ => new(verb, "none"),
        };
    }
}
