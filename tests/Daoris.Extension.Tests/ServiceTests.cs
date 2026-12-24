using System.Text.Json;
using Daoris.Views;
using Xunit;

namespace Daoris.Extension.Tests;

/// <summary>A service that brings no panel, installed from the folder of its build and used by a real host.</summary>
public sealed class ServiceTests : HostProcess
{
    string Book => Path.Combine(Home, "daybook");

    void Set(string note, string every) => File.WriteAllText(Path.Combine(Directory.CreateDirectory(Book).FullName, "daybook.json"),
        JsonSerializer.Serialize(new { note, every }));

    /// <summary>One conversation to its end. Echo hands back what the runtime gave it to do.</summary>
    async Task<string?> Told(Seat seat, string text)
    {
        var id = (await seat.Press("home", "start", new { role = "builder", folder = Work, text })).GetProperty("session").GetString();
        return (await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == $"session/{id}" && r.Evidence.Close is not null))).Evidence.Close!.Result;
    }

    static Task<ExtensionLayer> Says(Seat seat, string line) => seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "extensions")?.Extensions?
        .SingleOrDefault(e => e.Name == "Daoris.Example.Daybook")?.Layers.SingleOrDefault(l => l.Says == line));

    [Fact]
    public async Task A_service_changes_a_start_follows_its_end_and_keeps_its_own_time_across_a_restart_without_a_panel()
    {
        await Done("extension", "install", Example("Echo"));
        await Done("extension", "install", Example("Daybook"));

        Set("Answer in Dutch.", "01:00:00");
        await Serve(async seat =>
        {
            await Says(seat, "0 finished since the last page.");   // the window does not wait for a service, so a start before this line would pass it by
            Assert.Equal("Answer in Dutch.\n\nFirst light", await Told(seat, "First light"));
            await Says(seat, "1 finished since the last page.");
            Assert.DoesNotContain(await seat.Open("home"), row => row.Panel is not null);
        });
        Assert.Empty(Directory.GetFiles(Book, "*.md"));

        // What it had followed is in the record, and the reminder it sets now keeps to the new interval.
        Set("Answer in Dutch.", "00:00:01");
        await Serve(async seat =>
        {
            await Says(seat, "0 finished since the last page.");
            Assert.EndsWith("Answer in Dutch. First light", File.ReadAllText(Assert.Single(Directory.GetFiles(Book, "*.md"))).Replace("  ", " "));
        });

        await Done("extension", "remove", "Daoris.Example.Daybook");
        await Serve(async seat => Assert.Equal("Last light", await Told(seat, "Last light")));
    }
}
