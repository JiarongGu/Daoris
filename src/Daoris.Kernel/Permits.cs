namespace Daoris.Kernel;

/// <summary>The acts a caller holds or lacks (D397, `docs/rebuild/25-grants.md`): root holds all, anyone else only where a rule grants one, and `grant` writes the rules.</summary>
public static class Acts
{
    public const string Operate = "operate", Configure = "configure", Grant = "grant", Answer = "answer", Close = "close", Interrupt = "interrupt", PluginSwitch = "plugin.switch", PluginAccept = "plugin.accept";

    public static IReadOnlyList<string> Held { get; } = [Operate, Configure, Grant, Answer, Close, Interrupt, PluginSwitch, PluginAccept];
}

/// <summary>What a unit asks where it once asked who the caller is: does the caller hold the act at the place? The gate answers.</summary>
public interface IPermits
{
    bool Holds(Actor by, string act, string place = "machine");

    /// <summary>Whether the caller is root, which no rule is read against: the one question that is not an act, asked where a decision (not a permission) is skipped, and where a record names the owner.</summary>
    bool IsRoot(Actor by);
}
