using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The native dialog and the console start in the system language.
/// Translate typed Words and casting diagnostics. Leave names and authored text alone.</summary>
public sealed class Catalogue
{
    readonly Dictionary<string, string> text;
    internal readonly JsonSerializerOptions Detail = new(Messages.Json)
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public Catalogue(string? language = null)
    {
        language ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh-Hans" : "en";
        using var resource = typeof(Catalogue).Assembly.GetManifestResourceStream($"catalogue.{language}.json");
        text = JsonSerializer.Deserialize<Dictionary<string, string>>(resource!)!;
        Detail.Converters.Add(new Translation(this));
    }

    internal string this[string key] => text.GetValueOrDefault(key, key);

    public string Describe(Exception failure) => failure switch
    {
        Runtime.RuntimeService.RestartRequired restart => WindowFeed.Describe(restart),
        Kernel.EarlierBuildException => this["views.earlierHome"],
        _ => failure.Message,
    };

    internal string Say(Words words) => words.Args is null ? this[words.Key] :
        Regex.Replace(this[words.Key], @"\{(\w+)\}", match => words.Args.GetValueOrDefault(match.Groups[1].Value, match.Value));

    sealed class Translation(Catalogue words) : JsonConverter<Words>
    {
        public override Words Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, Words value, JsonSerializerOptions options) => writer.WriteStringValue(words.Say(value));
    }

    internal PressReply Translate(PressReply result)
    {
        if (result.Casting is not { } casts) return result;
        string? Label(string? key) => key is null ? null : this[key];
        return result with { Casting = [.. casts.Select(cast => cast with
        {
            Problem = Label(cast.Problem), SaveProblem = Label(cast.SaveProblem),
            Models = [.. cast.Models.Select(model => model with { Unavailable = Label(model.Unavailable) })],
        })] };
    }
}
