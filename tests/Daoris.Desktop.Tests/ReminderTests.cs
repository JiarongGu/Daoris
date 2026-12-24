using System.Text.Json;
using Daoris.Testing;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Desktop.Tests;

/// <summary>When a person is reminded of what waits, and where a press on the reminder leads. No window opens and nothing reaches the real desktop.</summary>
public sealed class ReminderTests
{
    sealed class Desk : IDesk
    {
        public List<Call> Shown { get; } = [];
        public Call? Standing { get; private set; }
        public bool Watched { get; set; }
        public int Fronted { get; private set; }
        public Reminder? Reminder { get; set; }
        public void Post(Action act) => act();
        public void Show(Call call) { Shown.Add(call); Standing = call; }
        public void Clear() => Standing = null;
        // A window that comes forward is activated on the way.
        public void Front() { Fronted++; Watched = true; Reminder!.Seen(); }
    }

    static readonly Call question = new("session/7", "Orchard asks", "Which bed comes first?"), card = new("session/8", "Meadow asks to: run a command", "npm test");
    readonly FakeClock clock = new();
    readonly Desk desk = new();
    readonly List<string> visits = [];
    readonly Reminder reminder;

    public ReminderTests() => desk.Reminder = reminder = new(desk, visits.Add, clock);

    void Pass() => clock.Now += Reminder.Settle;

    [Fact]
    public void Someone_elsewhere_is_reminded_once_and_a_press_leads_to_what_waits()
    {
        reminder.Take(question);
        Assert.Empty(desk.Shown);
        Pass();
        Assert.Equal([question], desk.Shown);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Single(desk.Shown);
        reminder.Open();
        Assert.Equal(["session/7"], visits);
        Assert.Equal((1, null), (desk.Fronted, desk.Standing));
        reminder.Open();
        Assert.Single(visits);
    }

    [Fact]
    public void Nobody_is_reminded_of_what_is_in_sight_or_settled_at_once()
    {
        desk.Watched = true;
        reminder.Take(question);
        Pass();
        desk.Watched = false;
        clock.Now += TimeSpan.FromMinutes(1);
        reminder.Take(card);
        reminder.Take(null);
        Pass();
        Assert.Empty(desk.Shown);
    }

    [Fact]
    public void A_reminder_goes_when_it_is_settled_or_the_person_is_back()
    {
        reminder.Take(question);
        Pass();
        reminder.Take(null);
        Assert.Null(desk.Standing);
        reminder.Take(card);
        Pass();
        Assert.Equal(card, desk.Standing);
        reminder.Seen();
        Assert.Null(desk.Standing);
    }

    [Fact]
    public void The_latest_replaces_the_one_before_it_and_is_what_a_press_leads_to()
    {
        reminder.Take(question);
        Pass();
        reminder.Take(card);
        Assert.Null(desk.Standing);
        Pass();
        reminder.Open();
        Assert.Equal(["session/8"], visits);
    }

    [Fact]
    public void Words_are_cut_to_what_the_system_takes_and_never_inside_a_character()
    {
        Assert.Equal("short", TrayDesk.Fit("short", 63));
        Assert.Equal(new string('a', 62) + "…", TrayDesk.Fit(new('a', 64), 63));
        Assert.Equal(new string('a', 61) + "…", TrayDesk.Fit(new string('a', 61) + "🌱🌱", 63));
    }

    [Fact]
    public async Task The_page_says_what_waits_and_is_led_back_to_it()
    {
        var (dispatcher, events, calls) = (new MessageDispatcher(), new EventBus(), new List<Call?>());
        var module = new ViewsModule(dispatcher, events);
        using var ipc = new IpcHostBridge(new() { Dispatcher = dispatcher });
        async Task Say(string payload)
        {
            var reply = await ipc.HandleIncomingAsync($$"""{"module":"VIEWS","type":"CALL","id":"one","payload":{{payload}}}""").WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(JsonSerializer.Deserialize<JsonElement>(reply!).GetProperty("success").GetBoolean(), reply);
        }
        await Say("null");
        module.Called = calls.Add;
        await Say("""{"place":"session/7","title":"Orchard asks","text":"Which bed comes first?"}""");
        await Say("null");
        Assert.Equal([question, null], calls);

        var led = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var listener = events.Subscribe("VIEWS", "VISIT", e =>
        {
            led.TrySetResult(Assert.IsType<JsonElement>(e.Payload).GetProperty("place").GetString());
            return Task.CompletedTask;
        });
        module.Visit("session/7");
        Assert.Equal("session/7", await led.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
