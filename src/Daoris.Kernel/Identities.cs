namespace Daoris.Kernel;

/// <summary>The identities and words more than one unit speaks. Authority (Work) stands on these alone, so it never references the units it
/// authorises.</summary>
public sealed record RepoId(string Value);
/// <summary>The one id of a piece of work: minted `s-<8 hex>` by Work when it is opened, and the name of its line of parts, its copy, its branch, its landing and the actors that serve it.</summary>
public sealed record SessionId(string Value);

/// <summary>Whether a candidate is part of a line.</summary>
public enum Landing { Landed, NotLanded, Unknown }

/// <summary>Code's proof that a session's work is on a line: the session it is for, the line, its tip and the answer.</summary>
public sealed record BoundWitness(SessionId Session, string Line, string Tip, Landing Answer);
