using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Hal;

namespace Daoris.Host;

/// <summary>What a text says once an earlier home is in another folder (note 227): the home's own path in whatever spelling, and the names that are new there. Text goes in as it is
/// kept, JSON and JSON within JSON included, so an escape is one more way to write a character. What stands beside a place says whether it is the home's: a language without spaces
/// runs on into it, and a longer name or another path around it is somebody else's.</summary>
sealed class Relocation
{
    const string Between = @"(?:\\+|/+)";
    // How much of the text on either side is looked at.
    const int Near = 400;
    static readonly char[] Separators = ['/', '\\', ':'];
    static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    readonly FilePath home;
    readonly FilePath[] known;
    readonly string[] beside, own;
    readonly StringComparison comparison;
    readonly Regex places, tokens;
    readonly Regex? words;
    readonly IReadOnlyDictionary<string, string> names, branches;

    /// <param name="homes">Every name the earlier home went by.</param>
    /// <param name="beside">The folders beside them whose names begin as theirs do.</param>
    /// <param name="names">The ids that stand for something else here.</param>
    /// <param name="branches">The branches its work goes on on.</param>
    /// <param name="words">Lines that stay as they were said, wherever they stand.</param>
    public Relocation(IEnumerable<FilePath> homes, FilePath home, bool foldsCase, IEnumerable<string> beside, IReadOnlyDictionary<string, string> names,
        IReadOnlyDictionary<string, string> branches, IEnumerable<string>? words = null)
    {
        (this.home, this.names, this.branches) = (home, names, branches);
        comparison = foldsCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        this.beside = [.. beside];
        // The longest first, so a name that goes on from another is taken whole.
        known = [.. homes.OrderByDescending(h => h.Text.Length)];
        var whole = Slashes.Replace(home.Text, "/");
        own = whole[0] == '/' ? [whole] : [whole, $"/{char.ToLowerInvariant(whole[0])}{whole[2..]}", $"/mnt/{char.ToLowerInvariant(whole[0])}{whole[2..]}"];
        var place = string.Join('|', known.Select((h, i) => $"(?<h{i}>{Rooted(h)})"));
        var branch = branches.Count == 0 ? "" : $"|(?<branch>{string.Join('|', branches.Keys.OrderByDescending(b => b.Length).Select(Regex.Escape))})";
        places = new($"(?{(foldsCase ? "i" : "")}:{place}){branch}", RegexOptions.CultureInvariant | RegexOptions.Compiled);
        // What a return saved is a commit in the repository, kept under the id it had.
        tokens = new(names.Count == 0 ? "(?!)" : $"(?<!saves/)(?:{string.Join('|', names.Keys.Select(Regex.Escape))})", RegexOptions.CultureInvariant | RegexOptions.Compiled);
        string[] said = [.. (words ?? []).SelectMany(Spellings).Distinct(StringComparer.Ordinal).OrderByDescending(w => w.Length)];
        if (said.Length > 0) this.words = new(string.Join('|', said.Select(Regex.Escape)), RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    public string Text(string text)
    {
        if (words is null) return Moved(text);
        var said = new StringBuilder();
        var at = 0;
        foreach (Match kept in words.Matches(text))
        {
            said.Append(Moved(text[at..kept.Index])).Append(kept.Value);
            at = kept.Index + kept.Length;
        }
        return said.Append(Moved(text[at..])).ToString();
    }

    string Moved(string text)
    {
        var placed = places.Replace(text, found => !Stands(found, text) ? found.Value
            : found.Groups["branch"] is { Success: true, Value: var branch } ? branches[branch] : Spelled(found, text));
        return names.Count == 0 ? placed : tokens.Replace(placed, found => Elsewhere(placed, found.Index) ? found.Value : names[found.Value]);
    }

    /// <summary>Whether a text names the earlier home.</summary>
    public bool Names(string text) => places.Matches(text).Any(found => !found.Groups["branch"].Success && Stands(found, text));

    /// <summary>Whether somebody says something in this line about what is the home's, and does not only name it. A path alone means the thing itself, wherever that is now.</summary>
    public bool Speaks(string line) => Moved(line) != line
        && Regex.Replace(tokens.Replace(places.Replace(line, "\0"), "\0"), @"[!-~-[""'`]]*\x00[!-~-[""'`]]*", "").Any(char.IsLetter);

    public FilePath Path(FilePath path) => FilePath.Parse(Moved(path.Text));

    // One root is written as this system does, as a shell on Windows does (/d) or as its Linux does (/mnt/d).
    static string Rooted(FilePath folder)
    {
        var text = folder.Text;
        var segments = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var share = text.StartsWith("//", StringComparison.Ordinal);
        var root = share ? $"{Between}{Written(segments[0])}" : text[0] == '/' ? "" : $"(?:(?<drive>{text[0]}):|(?<mount>/(?:mnt/)?){text[0]}(?=/))";
        // The first separator says how all of them are written.
        return root + string.Concat((text[0] == '/' && !share ? segments : segments[1..]).Select((segment, i) => (i == 0 ? @"(?<between>\\+|/+)" : Between) + Written(segment)));
    }

    // A character as itself, as JSON may escape it and as an address does.
    static string Written(string name) => string.Concat(name.EnumerateRunes().Select(rune =>
    {
        var one = rune.ToString();
        if (Rune.IsLetterOrDigit(rune) && rune.IsAscii || one is "-" or "_" or ".") return Regex.Escape(one);
        var escaped = string.Concat(one.Select(unit => $@"\\+u(?i:{(int)unit:x4})"));
        return $"(?:{Regex.Escape(one)}|{escaped}|(?i:{Regex.Escape(Uri.EscapeDataString(one))}))";
    }));

    static bool Address(Match found, string text) => found.Value.Contains('%') || text.AsSpan(0, found.Index).EndsWith("file:///");

    string Spelled(Match found, string text)
    {
        var between = found.Groups["between"].Value;
        var address = Address(found, text);
        var share = home.Text.StartsWith("//", StringComparison.Ordinal);
        var segments = home.Text.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(s => address ? Uri.EscapeDataString(s) : s).ToArray();
        if (home.Text[0] == '/') return (share ? between + between : between) + string.Join(between, segments);
        var drive = found.Groups["mount"] is { Success: true, Value: var mount } ? mount + char.ToLowerInvariant(home.Text[0]) : home.Text[..2];
        return drive + between + string.Join(between, segments[1..]);
    }

    // ---- whose it is, by what stands beside it ----

    bool Stands(Match found, string text)
    {
        var end = found.Index + found.Length;
        var (before, after) = (Read(text[Math.Max(0, found.Index - Near)..found.Index]), Read(text[end..Math.Min(text.Length, end + Near)]));
        var run = Run(before);
        if (found.Groups["branch"].Success)
            // A branch stands alone, after its reference's own beginning, in a range or after what it is given to. Anything else before a slash is a folder.
            return (Begins(run) || run.EndsWith("refs/heads/", StringComparison.Ordinal) || run.EndsWith("..", StringComparison.Ordinal)
                    || run is [.., ':'] and not [_, ':'] && run.IndexOfAny(Separators) == run.Length - 1)
                && !(after is ['/' or '\\', var next, ..] && char.IsLetterOrDigit(next)) && Ends(after);
        if (Address(found, text)) after = Uri.UnescapeDataString(after);
        var name = known.Where((_, i) => found.Groups[$"h{i}"].Success).First().Name;
        if (beside.Any(other => other.Length > name.Length && other.StartsWith(name, comparison) && after.StartsWith(other[name.Length..], comparison))) return false;
        // A drive's letter begins a path wherever it stands. A path that begins with a separator can be the rest of a longer one.
        return (found.Groups["drive"].Success ? !(before is [.., var last] && (char.IsAsciiLetterOrDigit(last) || last == '_')) : Begins(run) || run == "file:") && Ends(after);
    }

    // Several backslashes before a code are a separator and then the escape.
    static readonly Regex Escaped = new(@"(?<lead>\\+)u(?<code>[0-9a-fA-F]{4})|\\+(?<quote>"")|(?<!\\)\\[nrtbf]|\\{2,}[nrtbf](?![A-Za-z0-9_.-])", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex Slashes = new(@"[\\/]+", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>A stretch of kept text as whoever wrote it meant it: an escape is its character, and a line break is one.</summary>
    static string Read(string kept) => !kept.Contains('\\') ? kept : Escaped.Replace(kept, found =>
        found.Groups["code"] is { Success: true, Value: var code } ? (found.Groups["lead"].Length > 2 ? "\\" : "") + (char)Convert.ToInt32(code, 16)
        : found.Groups["quote"].Success ? "\"" : "\n");

    /// <summary>What a text ends with, unbroken, as a path or a name would be.</summary>
    static string Run(string before)
    {
        var at = before.Length;
        while (at > 0 && (char.IsLetterOrDigit(before[at - 1]) || before[at - 1] is '_' or '-' or '.' or '~' or '/' or '\\' or ':')) at--;
        return before[at..];
    }

    // Words of a language that sets no spaces can come right before. Within a path they are a folder's name.
    static bool Begins(string run)
    {
        if (run is [.., var word, ':'] && !char.IsAscii(word)) run = run[..^1];
        return run.Length == 0 || !char.IsAscii(run[^1]) && run.IndexOfAny(Separators) < 0;
    }

    static bool Ends(string after)
    {
        if (after.Length == 0) return true;
        if (char.IsAsciiLetterOrDigit(after[0]) || after[0] is '_' or '-') return false;
        if (after is ['.', var next, ..] && (char.IsAsciiLetterOrDigit(next) || next == '_')) return false;
        if (after[0] != '.' && !char.IsLetterOrDigit(after[0])) return true;
        // The sentence goes on, or a longer name does. Only a name leads on to what is in it.
        var at = 0;
        while (at < after.Length && (char.IsLetterOrDigit(after[at]) || after[at] is '_' or '-' or '.')) at++;
        return at == after.Length || after[at] is not ('/' or '\\');
    }

    static readonly Regex FromRoot = new(@"(?:[A-Za-z]:|(?:^|[\s""'(`=]))/[^""'<>|*?\n:]*$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Whether an id names a folder in a copy of the home that somebody keeps in another place. It has that name there still.</summary>
    bool Elsewhere(string text, int at)
    {
        const string copies = "/copies/";
        var before = Slashes.Replace(Read(text[Math.Max(0, at - Near)..at]), "/");
        if (before.Contains('%')) before = Uri.UnescapeDataString(before);
        if (!before.EndsWith(copies, StringComparison.Ordinal)) return false;
        var folder = before[..^copies.Length];
        // The checkouts of a repository of WSL lie in a folder of that system.
        return !folder.EndsWith("/.daoris", StringComparison.Ordinal) && !own.Any(h => folder.EndsWith(h, comparison)) && FromRoot.IsMatch(folder);
    }

    // The record holds a line as it is or as JSON writes it, once or within JSON again.
    static IEnumerable<string> Spellings(string line)
    {
        yield return line;
        foreach (var options in new[] { JsonSerializerOptions.Default, Relaxed })
        {
            var once = JsonSerializer.Serialize(line, options)[1..^1];
            yield return once;
            yield return JsonSerializer.Serialize(once, options)[1..^1];
        }
    }
}
