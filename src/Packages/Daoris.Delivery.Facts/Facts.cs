using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Delivery;

/// <summary>Whether the repositories a change may touch were analysed, and why not where they were not.</summary>
public readonly record struct DependencyCoverage(bool Analysed, string? Failure);

/// <summary>One requirement a project declares: a program that is run, or a role that reads.</summary>
public sealed record Check(string Name, string? Run, int Minutes, string? Role = null, string? Scope = null);

/// <summary>The commit a submission is judged by, with what it has to pass and how it lands.</summary>
public record Candidate(string Commit, string Tree, string Head, Check[] Checks, string? Land = null, bool Disabled = false, bool Merged = false)
{
    /// <summary>Why nothing lands it by itself. Without a command a press lands nothing either, so that comes before landing being off.</summary>
    public string? Hold => Land is null ? "missing" : Disabled ? "disabled" : null;
}

public sealed record LandingProof(string State, string Line, string Commit, string Head, string? Tree, string[] Paths,
    string? Reason = null, string? Proof = null, string? Wait = null);
public sealed record Carry(string Commit, string Tree, string Reason);
public sealed record Requirement(string Commit, string Tree, Check Check, string State, string? Reason = null,
    string? Output = null, bool Interrupted = false, Review? Review = null, string? Inputs = null, int Round = 1,
    Carry? CarriedTo = null);
public sealed record Review(string Session, string Provider, string Model, string? Effort, string Family, bool Fallback,
    string Revision, string Patch, string Verdict, string Findings, string? PatchId);

/// <summary>What one reader brought back, for a project's requirement and for plain work alike.</summary>
public sealed record ReadReport(string Session, string? Result, string? Reason, ReaderCompletion? Reader = null, bool Expired = false)
{
    /// <summary>What this report proves on its own: the run that handed back exited cleanly and uninterrupted, says which model of which family read, the
    /// reader is acceptable and of another family unless it fell back, and its result is a verdict. Otherwise the reason it proves nothing.</summary>
    public ((string Verdict, string Findings) Verdict, ReaderCompletion Reader, string? Miss) Judge(Func<string?, bool> accepts, string? earlier)
    {
        static ((string, string), ReaderCompletion, string?) No(string why) => (default, null!, why);
        // A reader that is ended is cut mid-turn too, so what ended it is said before the cut that follows from it.
        if (Reason is not null) return No(Reason);
        if (Reader is { Unclean: true }) return No("The reader did not exit cleanly.");
        if (Reader is { Interrupted: true }) return No("The reading turn was interrupted.");
        if (Reader is not { Run: > 0, Turn: > 0, HandedBack: true, Exit: not null } reader) return No("Incomplete reading.");
        if (string.IsNullOrWhiteSpace(reader.Revision)) return No("Missing reader configuration revision.");
        if (!accepts(Session) ||
            string.IsNullOrWhiteSpace(reader.Model) || string.IsNullOrWhiteSpace(reader.Provider) ||
            string.IsNullOrWhiteSpace(reader.Family) || reader.Family == earlier && !reader.Fallback)
            return No("The reader, model or family did not satisfy the reading.");
        return VerdictOf(Result) is { } verdict ? (verdict, reader, null) : No("Missing or invalid verdict.");
    }

    static (string Verdict, string Findings)? VerdictOf(string? text)
    {
        if (text is null) return null;
        try
        {
            var value = JsonElement.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (value.ValueKind == JsonValueKind.Object &&
                value.TryGetProperty("verdict", out var v) && v.ValueKind == JsonValueKind.String &&
                v.GetString() is string verdict && verdict is "pass" or "fix" &&
                value.TryGetProperty("findings", out var f) && f.ValueKind == JsonValueKind.String &&
                f.GetString() is string findings && (verdict == "pass" || !string.IsNullOrWhiteSpace(findings)))
                return (verdict, findings);
        }
        // Parse can reject the input text and GetString decodes escaped UTF-16 lazily.
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) { }
        return null;
    }
}
