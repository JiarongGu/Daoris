using Daoris.Runtime;
using Xunit;

namespace Daoris.Driver.Grok.Tests;

public sealed class AccountTests
{
    [Fact]
    public async Task Available_models_are_not_evidence_of_a_signed_in_account()
    {
        const string offer = """
            {"id":1,"result":{"authMethods":[{"id":"grok.com"}],"_meta":{"modelState":{"availableModels":[{"modelId":"sky"}]}}}}
            """;
        using var messages = new StringWriter();
        var absent = await Login.Inspect(new StringReader(offer), messages, default);
        Assert.Equal(AccountPhase.SignedOut, absent.Phase);
        Assert.DoesNotContain("authenticate", messages.ToString());

        const string reply = """
            {"method":"_x.ai/mcp/servers_updated","params":{}}
            {"id":2,"result":{"_meta":{"email":"agent@example.test"}}}
            {"id":3,"error":{"code":-32601,"message":"Method not found"}}
            """;
        var found = await Login.Inspect(new StringReader(offer.Replace("grok.com", "cached_token") + "\n" + reply), messages, default);
        Assert.Equal((AccountPhase.SignedIn, "agent@example.test", "sky"), (found.Phase, found.Identity, Assert.Single(found.Models!)));
        Assert.Contains("cached_token", messages.ToString());

        var expired = offer.Replace("grok.com", "cached_token") + "\n" + """{"id":2,"error":{"code":-32000,"message":"Authentication required"}}""";
        Assert.Equal(AccountPhase.SignedOut, (await Login.Inspect(new StringReader(expired), messages, default)).Phase);
    }
}
