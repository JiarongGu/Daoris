using System.Text.Json;
using Xunit;

namespace Daoris.Driver.Cross.Tests;

public sealed class DriverFieldsTests
{
    [Fact]
    public void Optional_identifiers_allow_absence_but_never_an_empty_name()
    {
        var fields = JsonElement.Parse("""{"absent":null,"empty":"","id":"one"}""");
        Assert.Null(fields.Optional("absent"));
        Assert.Null(fields.Field("missing").Optional("id"));
        Assert.Equal("one", fields.Optional("id"));
        Assert.Equal("", fields.Text("empty"));
        Assert.Throws<JsonException>(() => fields.Optional("empty"));
    }
}
