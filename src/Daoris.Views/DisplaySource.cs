using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>One contribution to a window watch. Apply receives the previous panel and the next record of a named kind,
/// in record order including replay. Return the same panel for no change, or null to withdraw it. Id names the slot.</summary>
public sealed record DisplaySource(string Id, IReadOnlyList<string> Kinds, Func<Panel?, Read, Panel?> Apply);

/// <summary>Authored content for the current place or every place. File selects the same renderer as a document
/// in the inspector. A target opens through the window's own navigation.</summary>
public sealed record Panel(string Title, string Text, string? File = null, string? Place = null, string? Target = null);
