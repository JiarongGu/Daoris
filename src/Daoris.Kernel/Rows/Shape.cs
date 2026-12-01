namespace Daoris.Kernel.Rows;

/// <summary>How a row is drawn, said by the source that publishes it, so a window draws a new unit's or a plugin's rows with no change of its own (D386).
/// A closed set: Line is one row's line (the default), Card a question to the owner with its acts, SaidOwner and SaidAgent words in a conversation, Fold a
/// summary that opens to its children, Rule a labelled step in a story, Run a delivery run with its Requirement lines under it, Form a composer with its
/// picks under it, Command a palette entry, Status an item of the status bar, Activity a place of the activity bar, Setting a setting's control, Phase a step of a longer act, Account an account with its phases and acts, and Region a place,
/// a region of it or a section: structure that holds other rows and judges nothing. Digest is what happened since the owner left (its lines jump to their rows), Well a text
/// drawn as written in mono that scrolls inside its own box (an agent's last lines, a file's text, under its detail where it has one), and Agent one actor at work (its
/// state, account, tier and age) in the rail. Item is a line of a list that has no state of its own to mark (a plan's change, what stops it): its words, its detail and its acts, the first of them the one the line is for.
/// Need is one requirement of an ask with the proof each quest gives it under it (its children, each opening the line that gave it).
/// Lane is a quest's line of work in an ask: its state, wait and the session it opens, with its delivery run under it.
/// Fact is one thing a source states about what it describes, a label and its value on one line with no state mark (the repository a line runs in, a file and its counts).</summary>
public enum Shape { Line, Card, SaidOwner, SaidAgent, Fold, Rule, Run, Requirement, Form, Command, Status, Setting, Phase, Region, Activity, Account, Digest, Well, Agent, Item, Fact, Need, Lane }
