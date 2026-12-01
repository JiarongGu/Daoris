namespace Daoris.Kernel.Rows;

/// <summary>How a row is drawn, said by the source that publishes it, so a window draws a new unit's or a plugin's rows with no change of its own (D386).
/// A closed set: Line is one row's line (the default), Card a question to the owner with its acts, SaidOwner and SaidAgent words in a conversation, Fold a
/// summary that opens to its children, Rule a labelled step in a story, Run a delivery run with its Requirement lines under it, Form a composer with its
/// picks under it, Command a palette entry, Status an item of the status bar, Activity a place of the activity bar, Setting a setting's control, Phase a step of a longer act, Account an account with its phases and acts, Well a passage of text drawn as written in mono (a file's text), and Region a place,
/// a region of it or a section: structure that holds other rows and judges nothing.</summary>
public enum Shape { Line, Card, SaidOwner, SaidAgent, Fold, Rule, Run, Requirement, Form, Command, Status, Setting, Phase, Region, Activity, Account, Well }
