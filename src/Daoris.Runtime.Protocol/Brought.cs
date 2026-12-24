using System.Text.Json.Serialization;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>What became of one thing of a setup (note 117): it is in force; it is there whatever was chosen, since its program gives no way to leave it
/// out; it is there to be chosen and was not; the role or its account decides it instead; this driver has no way to hand it over; its file could not be
/// read; or the program could not start it.</summary>
public enum BroughtState { Here, Always, Unchosen, Role, Unsupported, Unreadable, Failed }

/// <summary>One thing of the setup a maker's program already had, as an opened run has it: which part it is, whose it is, its name, the file or folder it
/// came from, and in <paramref name="Detail"/> what the file or the program said where it is not simply there.</summary>
public sealed record Brought(SetupPart Part, SetupFrom From, string Name, string? Path = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] BroughtState State = BroughtState.Here, string? Detail = null);
