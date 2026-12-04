namespace Daoris.Kernel.Rows;

/// <summary>How a row is drawn, said by the source that publishes it, so a window draws a new unit's or a plugin's rows with no change of its own (D386).
/// A closed set: Line is one row's line (the default), Card a question to root with its acts, SaidTo and SaidAgent words in a conversation, Fold a
/// summary that opens to its children, Rule a labelled step in a story, Landing a landing with its Requirement lines under it, Form a composer with its
/// picks under it, Command a palette entry, Status an item of the status bar, Activity a place of the activity bar, Setting a setting's control, Phase a step of a longer act, Account an account with its phases and acts, and Region a place,
/// a region of it or a section: structure that holds other rows and judges nothing. Digest is what happened since root left (its lines jump to their rows), Well a text
/// drawn as written in mono that scrolls inside its own box (an agent's last lines, a file's text, under its detail where it has one), and Agent one actor at work (its
/// state, account, tier and age) in the rail. Item is a line of a list that has no state of its own to mark (a plan's change, what stops it): its words, its detail and its acts, the first of them the one the line is for.
/// Entry is a one-line row that opens in place (a thread of Home, a rule, an audit line): closed it draws its state mark, title, detail, its children of class `glance` and its state's word with what it waits on and until when; opened (class `fold-open`, else `fold`), its other children and its acts.
/// Fact is one thing a source states about what it describes, a label and its value on one line with no state mark (the repository a line runs in, a file and its counts).
/// Providers is the list of what an account can be added of, its children one row each (a name, what it is, its state, its acts), which a window filters once it is long.</summary>
public enum Shape { Line, Card, SaidTo, SaidAgent, Fold, Rule, Landing, Requirement, Form, Command, Status, Setting, Phase, Region, Activity, Account, Digest, Well, Agent, Item, Fact, Entry, Providers }
