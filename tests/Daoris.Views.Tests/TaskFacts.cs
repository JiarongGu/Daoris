using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Work;

namespace Daoris.Views.Tests;

static class TaskFacts
{
    public static Message Open(string id = "a", string? parent = null, string[]? needs = null, string repository = "lib",
        object? retrospective = null, string brief = "Change schema words", string? workspace = null, bool within = false, string title = "Same", string folder = "/work", string? room = null) =>
        new("task.opened@1", id) { Body = JsonSerializer.Serialize(new
        {
            repository, folder, branch = "next", title, brief,
            role = id, parent, needs = needs ?? [], retrospective, workspace, room, within,
        }) };

    public static Message Checking(long claim, DependencyCoverage coverage = default, string id = "a", string? text = null) =>
        new("task.checking@1", id) { Re = claim, Body = "42", Text = text,
        Attrs = Attrs.None.With("affected", Value.List(["lib"])).With("coverage", JsonSerializer.Serialize(coverage, Messages.Json)) };

    public static readonly object Run = new { name = "tests", run = "verify", minutes = 5 };
    public static Message Pin(string tree, long claim = 7, bool merged = false, object[]? checks = null) =>
        new("delivery.candidate@1", "a") { Re = claim, Body = JsonSerializer.Serialize(new
            { commit = "c-" + tree, tree, head = "h-" + tree, checks = checks ?? [Run], merged, tries = 3 }) };

    public static Message Result(string tree, string state) => new("delivery.check@1", "a") { Re = 7,
        Body = JsonSerializer.Serialize(new { commit = "c-" + tree, tree, check = Run, state, output = "raw {文}" }) };

    // Only tests comparing history with the live view need the Records fold.
    public sealed class History
    {
        readonly Board board = new();
        readonly List<TaskHistory> entries = [];
        public void Apply(Stored fact)
        {
            if (TaskHistory.Apply(board, fact) is { } entry) entries.Add(entry);
        }
        public BoardPage Read() => BoardPage.Read(JsonSerializer.Serialize(new { entries, start = "opening" }, Messages.Json));
    }

    public static (ViewService, Action<Message>) Submitted(object[]? checks = null, History? history = null)
    {
        var watch = SnapshotTests.Watch(history: history);
        watch.Fold(Open());
        watch.Fold(new("task.staffing@1", "a") { Re = 7 });
        watch.Fold(new("task.claimed@1", "a") { Body = "42" });
        watch.Fold(Checking(7));
        watch.Fold(Pin("one", checks: checks));
        return watch;
    }
}
