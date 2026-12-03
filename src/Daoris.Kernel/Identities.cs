namespace Daoris.Kernel;

/// <summary>The identities and words more than one unit speaks. Authority (Work) stands on these alone, so it never references the units it
/// authorises.</summary>
public sealed record RepoId(string Value);
/// <summary>The one id of a piece of work: minted `s-<8 hex>` by Work when it is opened, and the name of its line of parts, its copy, its branch, its landing and the actors that serve it.</summary>
public sealed record SessionId(string Value);

/// <summary>Whether a candidate is part of a line.</summary>
public enum Landing { Landed, NotLanded, Unknown }

