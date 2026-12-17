using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;

namespace Daoris.Views.Tests;

static class TaskFacts
{
    public static Message Open(string id = "a", string? parent = null, string? after = null, string repository = "lib",
        string[]? waits = null, object? retrospective = null, string brief = "Change schema words") =>
        new("task.opened@1", id) { Body = JsonSerializer.Serialize(new
        {
            repository, folder = "/work", branch = "next", title = "Same", brief,
            role = id, parent, after, waitingFor = waits ?? [], retrospective,
        }) };

    public static Message Checking(long claim, DependencyCoverage coverage = default) => new("task.checking@1", "a") { Re = claim, Body = "42",
        Attrs = Attrs.None.With("affected", Value.List(["lib"])).With("coverage", JsonSerializer.Serialize(coverage, Messages.Json)) };

    public static readonly object Run = new { name = "tests", run = "verify", minutes = 5 };
    public static Message Pin(string tree, long claim = 7, bool merged = false, object[]? checks = null) =>
        new("delivery.candidate@1", "a") { Re = claim, Body = JsonSerializer.Serialize(new
            { commit = "c-" + tree, tree, head = "h-" + tree, checks = checks ?? [Run], merged, tries = 3 }) };

    public static Message Result(string tree, string state) => new("delivery.check@1", "a") { Re = 7,
        Body = JsonSerializer.Serialize(new { commit = "c-" + tree, tree, check = Run, state, output = "raw {文}" }) };

    // Compare the public record and live projection of the same facts.
    public static (ViewService, Action<Message>, Func<BoardPage>) Submitted(object[]? checks = null)
    {
        var (views, watch) = SnapshotTests.Watch();
        var board = new Board();
        var entries = new List<TaskHistory>();
        long seq = 0;
        void Fold(Message message)
        {
            watch(message);
            if (TaskHistory.Apply(board, new(++seq, null, default, message)) is { } entry) entries.Add(entry);
        }
        Fold(Open());
        Fold(new("task.staffing@1", "a") { Re = 7 });
        Fold(new("task.claimed@1", "a") { Body = "42" });
        Fold(Checking(7));
        Fold(Pin("one", checks: checks));
        return (views, Fold, () => BoardPage.Read(JsonSerializer.Serialize(new { entries, start = $"0/{seq}" }, Messages.Json)));
    }
}
