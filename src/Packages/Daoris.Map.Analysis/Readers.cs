using System.Text.Json;
using System.Xml;
using YamlDotNet.Core;

namespace Daoris.Map;

/// <summary>A half a reader found and the line it stands on.</summary>
public sealed record Found(Side Side, Surface Surface, int Line);

/// <summary>What one file says: its halves, and what was seen there and could not be turned into a key, which coverage shows.</summary>
public sealed record Findings(IReadOnlyList<Found> Halves, IReadOnlyList<string> Notes);

/// <summary>A file a reader claims and cannot read; the message says why (it is shown in coverage).</summary>
public sealed class Unreadable(string why) : Exception(why);

/// <summary>One file format that tells what a project provides or uses. It reports halves only and never runs anything. A file it cannot take whole it refuses
/// with <see cref="Unreadable"/>, so nothing half read passes for "none".</summary>
public interface IFileReader
{
    /// <summary>Named in coverage and beside each piece of evidence.</summary>
    string Name { get; }
    /// <summary>A change reads this reader's files again, though they are the same.</summary>
    int Version { get; }
    bool Claims(string path);
    Findings Read(string path, string text);
}

/// <summary>The readers of an analysis and the one rule of which reads a path: the project's own declaration first, then the first reader that claims it.</summary>
public sealed class Readers
{
    /// <summary>npm manifests, .NET projects, compose files and OpenAPI descriptions.</summary>
    public static readonly IReadOnlyList<IFileReader> Starters = [new NpmReader(), new DotnetReader(), new ComposeReader(), new OpenApiReader()];

    readonly IFileReader[] readers;

    /// <summary>These, in this order. To add one of your own: `new Readers([.. Readers.Starters, new Mine()])`.</summary>
    public Readers(IEnumerable<IFileReader> readers)
    {
        this.readers = [.. readers];
        if (Names.GroupBy(name => name).FirstOrDefault(same => same.Count() > 1) is { } taken) throw new ArgumentException($"There are two readers named {taken.Key}.");
    }

    internal IEnumerable<string> Names => readers.Select(reader => reader.Name).Append(MapDeclaration.Reader);

    /// <summary>The name and version of the reader that reads a path, or null where none does.</summary>
    public (string Name, int Version)? Claim(string path) =>
        path == MapDeclaration.File ? (MapDeclaration.Reader, MapDeclaration.Version)
        : readers.FirstOrDefault(reader => reader.Claims(path)) is { } claims ? (claims.Name, claims.Version) : null;

    /// <summary>What a claimed file says, or null where no reader claims it. <paramref name="kinds"/> are those a declaration may name.</summary>
    public Findings? Read(string path, string text, IReadOnlyCollection<string> kinds)
    {
        try
        {
            return path == MapDeclaration.File ? new(MapDeclaration.Halves(text, kinds), [])
                : readers.FirstOrDefault(reader => reader.Claims(path))?.Read(path, text);
        }
        catch (JsonException e) { throw new Unreadable($"Invalid JSON at line {e.LineNumber + 1}."); }
        catch (XmlException e) { throw new Unreadable($"Invalid XML at line {e.LineNumber}."); }
        catch (YamlException e) { throw new Unreadable($"Invalid YAML at line {e.Start.Line}."); }
    }
}
