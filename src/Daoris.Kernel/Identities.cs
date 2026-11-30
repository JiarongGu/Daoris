namespace Daoris.Kernel;

/// <summary>The identities and words more than one unit speaks. Authority (Work) stands on these alone, so it never references the units it
/// authorises.</summary>
public sealed record RepoId(string Value);
public sealed record RunId(string Value);
public sealed record QuestId(string Value);

/// <summary>Whether a candidate is part of a line.</summary>
public enum Landing { Landed, NotLanded, Unknown }

/// <summary>Code's proof that a quest's work is on a line: the quest it is for, the line, its tip and the answer.</summary>
public sealed record BoundWitness(QuestId Quest, string Line, string Tip, Landing Answer);
