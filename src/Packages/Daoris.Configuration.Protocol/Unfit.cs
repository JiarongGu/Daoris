using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>What stands between a role and one of its casts before any program runs.</summary>
public enum Obstacle { Provider, Driver, ModelName, Model, ReadOnly, Ask, Refuse }

/// <summary>Why a cast's driver cannot carry the role as it is set, by its parts and as a sentence that follows the cast's name. The parts are what a
/// reader decides or translates by, never the sentence. <paramref name="Act"/> is the class of the provider's own acts it cannot hold as the role says.</summary>
public sealed record Unfit(Cast Cast, Obstacle Obstacle, string Why, ActClass? Act = null);
