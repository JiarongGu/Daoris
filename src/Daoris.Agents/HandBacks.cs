namespace Daoris.Agents;

/// <summary>How a session she opened ended, in one sentence: her hand-back prompt and her `read_sessions` say each end in these words, so neither contradicts the other or her note.</summary>
public static class HandBacks
{
    /// <summary>The end of a session: landed (where), finished with nothing to land, stopped by root, refused at its landing, given up or failed, each with its cause where there is one.</summary>
    public static string Said(Ending e) => e.Kind switch
    {
        "landed" => $"landed on {e.Line} at {Short(e.Tip ?? "")}", "finished" => "finished with nothing to land", "stopped" => "stopped by root",
        "refused" => "refused at its landing", "given-up" => "given up", _ => "failed",
    } + (e.Cause?.Authored is { } why ? $" ({why})" : "");

    internal static string Short(string commit) => commit[..Math.Min(7, commit.Length)];
}
