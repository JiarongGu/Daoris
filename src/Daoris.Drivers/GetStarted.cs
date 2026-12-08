using Daoris.Kernel.Rows;

namespace Daoris.Drivers;

/// <summary>What the host reads of the machine for *Get started*: the repositories, those that hold no declaration yet, those whose builder nobody was cast
/// as, and whether anything was asked. The assistant reads the accounts itself.</summary>
public sealed record SetupStatus(IReadOnlyList<string> Repositories, IReadOnlyList<string> NotSetUp, IReadOnlyList<string> Uncast, bool Asked);

/// <summary>*Get started* (`start/1` to `start/5`: an account signed in, a repository, set up, its builder cast, an ask): the floor that needs no model, which changes with onboarding alone. A pure judgement of what the assistant read:
/// the assistant keeps the rows it last read and when to read them again.</summary>
static class GetStarted
{
    static readonly string[] Steps = [AssistantWords.StartAccount, AssistantWords.StartRepository, AssistantWords.StartSetup, AssistantWords.StartRoles, AssistantWords.StartAsk],
        Whens = [AssistantWords.StartAccountWhen, AssistantWords.StartRepositoryWhen, AssistantWords.StartSetupWhen, AssistantWords.StartRolesWhen, AssistantWords.StartAskWhen];

    /// <summary>The steps in order, as of this reading: each done, the first not done the next (it needs root), the rest to come; each opens the screen that does it, and one not done is drawn with a door to it (class `door`). `Told` is whether root has said anything to her.</summary>
    public static IEnumerable<Row> Rows(SetupStatus m, bool signedIn, bool told, DateTimeOffset now)
    {
        bool[] done = [signedIn, m.Repositories.Count > 0, m.Repositories.Count > 0 && m.NotSetUp.Count == 0, m.Repositories.Count > 0 && m.Uncast.Count == 0, m.Asked || told];
        string[] opens = ["settings/accounts", "settings/repositories", m.NotSetUp.FirstOrDefault() is { } s ? $"repository/{s}" : "settings/repositories", m.Uncast.FirstOrDefault() is { } u ? $"repository/{u}" : "settings/repositories", "home"];
        var next = Array.IndexOf(done, false);
        return Steps.Select((step, i) => new Row($"start/{i + 1}", Assistant.StartKind, 0, Text.Of(step), Text.Of(Whens[i]),
            done[i] ? RowState.Done : i == next ? RowState.NeedsYou : RowState.Todo, null, null, null, [], new Evidence("read", now, null), [], Shape.Inline, Opens: opens[i], Class: done[i] ? null : "door"));
    }
}
