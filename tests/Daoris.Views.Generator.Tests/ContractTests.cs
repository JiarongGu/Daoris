using System.Text.Json;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Views.Generator.Tests;

public sealed class ContractTests
{
    [Fact]
    public void The_page_has_the_current_Views_contract() =>
        Assert.True(TypeGenerator.Current(), "Run dotnet run --project src/Daoris.Views.Generator -- --write");

    sealed record Lists(IReadOnlyList<string> Names, IReadOnlyList<string?> Aliases,
        IReadOnlyDictionary<string, IReadOnlyList<int?>?>? Counts);

    [Fact]
    public void Null_collection_members_stay_on_the_wire_while_null_properties_are_omitted()
    {
        var contract = TypeGenerator.Generate([typeof(Lists)]);
        Assert.Contains("names: string[]", contract);
        Assert.Contains("aliases: (string | null)[]", contract);
        Assert.Contains("counts?: Record<string, (number | null)[] | null>", contract);
    }

    [Fact]
    public void Nested_evidence_includes_inherited_fields_and_omits_ignored_routing_data_like_the_wire()
    {
        var contract = TypeGenerator.Generate();
        string Fields(string name) => contract.Split($"export interface {name} {{\n")[1].Split('}')[0];
        var ran = new Report.Ran(1, "agent", null, null, null);
        var turn = new SessionFact.TurnEnded("s", 1, 1, ran, "yielded");
        var wire = JsonSerializer.SerializeToElement(turn, Messages.Json);
        var fields = Fields(nameof(SessionFact.TurnEnded));
        foreach (var field in wire.EnumerateObject()) Assert.Contains($"  {field.Name}", fields);
        Assert.Contains("questionEnded?: boolean", fields);
        Assert.DoesNotContain("kind:", fields);
        Assert.DoesNotContain("turn:", Fields(nameof(Report.Ran)));
        Assert.Contains("window: EntrySpan[]", Fields(nameof(SessionFact.RunOpened)));
        foreach (var cause in Enum.GetValues<RunCause>()) Assert.Contains(JsonSerializer.Serialize(cause, Messages.Json), contract);
    }

    [Fact]
    public void The_window_envelopes_reach_both_live_cards_and_model_entries()
    {
        var contract = TypeGenerator.Generate();
        Assert.Contains("asks: Permission[]", contract);
        Assert.Contains("entries: ContextEntry[]", contract);
    }

    [Fact]
    public void A_retryable_press_carries_its_key_and_version_and_a_refusal_keeps_authored_text()
    {
        var request = new PressRequest("r", 12, "send", JsonSerializer.SerializeToElement(new { text = "稿" }), "operation");
        var wire = JsonSerializer.SerializeToElement(request, Messages.Json);
        Assert.Equal(request.OperationId, wire.GetProperty("operationId").GetString());
        Assert.Equal(request.Version, wire.GetProperty("version").GetInt64());
        Assert.Equal("稿", wire.GetProperty("payload").GetProperty("text").GetString());
        var reply = new PressReply(Refusal: new(new("views.refused"), "原文"));
        var refused = JsonSerializer.SerializeToElement(reply, Messages.Json);
        Assert.False(refused.TryGetProperty("row", out _));
        Assert.Equal(reply.Refusal!.Text, refused.GetProperty("refusal").GetProperty("text").GetString());
    }
}
