using Daoris.Kernel;
using Xunit;

namespace Daoris.Plugins.Tests;

/// <summary>The wall (D389): a secret the plugin was granted is scrubbed from whatever it sends, in every form it may take, and a change to it reaches the plugin.</summary>
[Trait("Category", "Process")]
public class ScrubTests
{
    const string Marker = "[secret token]", Asks = """, "secrets": [ { "name": "token", "for": "the tests" } ]""";

    sealed class Kept(string value) : ISecrets
    {
        public string Value = value;
        public string? Read(string name) => name == "token" ? Value : null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_secret_is_scrubbed_in_every_form_from_what_a_plugin_sends_whether_handed_now_or_kept_from_before(bool cached)
    {
        var value = "to\"k\\en/+" + Guid.NewGuid().ToString("N");
        var echoed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = new Rig(o => o with { Secrets = new Kept(value), Log = words => { o.Log(words); if (words.EndsWith(": echoed", StringComparison.Ordinal)) echoed.TrySetResult(); } });
        rig.On(Rig.Manifest("echo", extra: Asks));
        var copy = Path.Combine(rig.Plugins.DataOf("stub"), "cached.txt");
        if (cached) File.WriteAllText(copy, value);   // a copy it kept from before, never asked for in this run

        var words = (await rig.Land()).Words;
        await echoed.Task.WaitAsync(Rig.Bound);
        File.Delete(copy);
        string logged;
        lock (rig.Logged) logged = string.Join('\n', rig.Logged);

        Assert.Equal($"{Marker} {Marker} {Marker} len {value.Length}", words);   // as it is, JSON- and URI-escaped
        Assert.Contains($"refused a frame it may not send: {Marker}", logged);   // its method
        foreach (var form in Leaks.Forms(value)) Assert.DoesNotContain(form, logged);   // its error stream: base64 after 0, 1 and 5 bytes among them
        Assert.DoesNotContain(value[..(value.Length / 2)], logged);   // cut across two lines: the line before
        Assert.DoesNotContain(value[(value.Length / 2)..], logged);   // and the line after
        Assert.Empty(Leaks.In(rig.Sub(""), value));   // what it emitted, journaled
    }

    [Theory]
    [InlineData("rq-")]   // in every request's id
    [InlineData("Pass")]   // an outcome
    public async Task A_short_value_is_scrubbed_from_free_text_alone_so_the_wire_still_reads(string value)
    {
        await using var rig = new Rig(o => o with { Secrets = new Kept(value) });
        rig.On(Rig.Manifest("echo", extra: Asks));

        var end = await rig.Land();

        Assert.Equal((Outcome.Pass, $"{Marker} {Marker} {Marker} len {value.Length}"), (end.Outcome, end.Words));
    }

    [Fact]
    public async Task A_secret_replaced_or_forgotten_ends_the_running_plugin_whose_surface_names_it_which_asks_again_at_its_next_start()
    {
        var kept = new Kept("first-" + Guid.NewGuid().ToString("N"));
        await using var rig = new Rig(o => o with { Secrets = kept });
        rig.On(Rig.Manifest("echo", extra: Asks));
        await rig.Land();

        rig.Plugins.SecretChanged("other");   // one its surface does not name
        Assert.True(rig.Plugins.IsRunning("stub"));
        kept.Value = "the-second-" + Guid.NewGuid().ToString("N");
        rig.Plugins.SecretChanged("token");
        Assert.False(rig.Plugins.IsRunning("stub"));

        Assert.EndsWith($"len {kept.Value.Length}", (await rig.Land()).Words);   // the new value, asked for again
    }
}
