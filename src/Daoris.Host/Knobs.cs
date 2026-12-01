namespace Daoris.Host;

/// <summary>The environment's test knobs, honoured only with `DAORIS_HOST_TESTING=1`; what is ignored is said in the log.</summary>
static class Knobs
{
    static string? Get(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    static bool Testing => Get("DAORIS_HOST_TESTING") == "1";

    /// <summary>`DAORIS_HOST_REGISTRY=<folder>` makes the agents' packages come from that folder, not from npm.</summary>
    public static string? Registry(Action<string> log)
    {
        if (Get("DAORIS_HOST_REGISTRY") is not { } folder) return null;
        if (Testing) return folder;
        log("DAORIS_HOST_REGISTRY is ignored: it is a test knob and needs DAORIS_HOST_TESTING=1");
        return null;
    }
}
