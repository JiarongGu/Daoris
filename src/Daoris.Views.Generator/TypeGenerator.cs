using System.Collections.Immutable;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Daoris.Configuration;
using Daoris.Runtime;

namespace Daoris.Views.Generator;

/// <summary>Follow the serializer's properties from each message, including the runtime
/// observations carried as evidence. Only the message roots need naming here.</summary>
static class TypeGenerator
{
    // Follow the replies and events through their envelopes. Snapshot and change
    // are nested, so a new event cannot silently reuse a different wire shape.
    static readonly Type[] Roots =
    [
        typeof(OpenRequest), typeof(OpenReply), typeof(WindowChange),
        typeof(ContextRequest), typeof(ContextReply),
        typeof(PressRequest), typeof(PressReply),
    ];

    static string PageFile()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
            if (File.Exists(Path.Combine(at.FullName, "Daoris.Rebuild.slnx")))
                return Path.Combine(at.FullName, "src", "Daoris.Page", "src", "gen", "views.ts");
        throw new InvalidOperationException("Run the generator in a rebuild checkout.");
    }

    public static int Main(string[] args)
    {
        if (args is ["--write"])
        {
            var path = PageFile();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Generate());
            return 0;
        }
        if (args is not ["--check"])
        {
            Console.Error.WriteLine("Use --check or --write.");
            return 2;
        }
        if (Current()) return 0;
        Console.Error.WriteLine("gen/views.ts is missing or stale. Run dotnet run --project src/Daoris.Views.Generator -- --write");
        return 1;
    }

    public static bool Current()
    {
        var file = PageFile();
        return File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(Generate()));
    }

    public static string Generate(Type[]? roots = null)
    {
        var text = new StringBuilder("// Generated from Daoris.Views by Daoris.Views.Generator. Do not edit.\n");
        var seen = new Dictionary<string, Type>(StringComparer.Ordinal);
        var pending = new Queue<Type>();
        var nullability = new NullabilityInfoContext();

        string Ts(Type type, NullabilityInfo? info = null)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string) || type == typeof(DateTimeOffset)) return "string";
            if (type == typeof(bool)) return "boolean";
            if (type == typeof(int) || type == typeof(long) || type == typeof(double)) return "number";
            if (type == typeof(JsonElement)) return "unknown";
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                var args = type.GetGenericArguments();
                // Only properties are omitted when null. A collection keeps every slot.
                string Member(int index, bool element = false)
                {
                    var child = info?.GenericTypeArguments[index];
                    var ts = Ts(args[index], child);
                    if (child?.ReadState != NullabilityState.Nullable) return ts;
                    return element ? $"({ts} | null)" : $"{ts} | null";
                }
                if (definition == typeof(IReadOnlyDictionary<,>) && args[0] == typeof(string)) return $"Record<string, {Member(1)}>";
                if (definition == typeof(IReadOnlyList<>) || definition == typeof(ImmutableArray<>) || definition == typeof(IEnumerable<>))
                    return Member(0, element: true) + "[]";
            }
            if (type.IsGenericType || !type.IsEnum && Messages.Json.GetTypeInfo(type).Kind != JsonTypeInfoKind.Object)
                throw new NotSupportedException($"No TypeScript representation for {type}.");
            if (seen.TryAdd(type.Name, type)) pending.Enqueue(type);
            else if (seen[type.Name] != type) throw new InvalidOperationException($"Both {type} and {seen[type.Name]} export {type.Name}.");
            return type.Name;
        }

        foreach (var root in roots ?? Roots) Ts(root);
        while (pending.TryDequeue(out var type))
        {
            if (type.IsEnum)
            {
                var values = Enum.GetValues(type).Cast<object>().Select(value => JsonSerializer.Serialize(value, type, Messages.Json));
                text.Append($"\nexport type {type.Name} = {string.Join(" | ", values)};\n");
                continue;
            }
            text.Append($"\nexport interface {type.Name} {{\n");
            foreach (var field in Messages.Json.GetTypeInfo(type).Properties.Where(p => p.Get is not null).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                var optional = field.IsGetNullable || field.ShouldSerialize is not null;
                var info = nullability.Create((PropertyInfo)field.AttributeProvider!);
                text.Append($"  {field.Name}{(optional ? "?" : "")}: {Ts(field.PropertyType, info)};\n");
            }
            text.Append("}\n");
        }
        if (roots is null) AppendCastDrafts(text);
        return text.ToString();
    }

    // The offline gallery can supply account readings, but only Runtime judges a draft.
    static void AppendCastDrafts(StringBuilder text)
    {
        text.Append("\nexport const castDrafts: { provider: boolean; model: boolean; conflict: boolean; verdict: CastVerdict }[] = [\n");
        foreach (var provider in new[] { null, "driver" })
        foreach (var model in new[] { null, "chosen" })
        foreach (var account in new[] { null, "other" })
        {
            var primary = account is null ? null : new Cast(provider, Account: "pinned");
            var verdict = CastVerdict.Draft(new(provider, model, Account: account), primary);
            var sample = new { provider = provider != null, model = model != null, conflict = account != null, verdict };
            text.Append($"  {JsonSerializer.Serialize(sample, Messages.Json)},\n");
        }
        text.Append("];\n");
    }
}
