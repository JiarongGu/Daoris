using Xunit;
using Xunit.Sdk;

namespace Daoris.Driver.Codex.Tests;

public sealed class SchemaTests : Rows
{
    [Fact]
    public void Fixtures_reject_a_reply_missing_a_required_field() =>
        Assert.ThrowsAny<XunitException>(() => Reply(Codec.Open(Launching, "tree"), new { codexHome = "/cast" }));

    [Fact]
    public void Fixtures_reject_a_nested_item_missing_its_text() =>
        Assert.ThrowsAny<XunitException>(() => Event("ItemCompletedNotification",
            new { threadId, turnId, completedAtMs = 2, item = new { type = "agentMessage", id = "m" } }));
}
