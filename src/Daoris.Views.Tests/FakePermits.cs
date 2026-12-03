using Daoris.Kernel;

namespace Daoris.Views.Tests;

/// <summary>The gate's answer, as far as the service asks it (D397): root holds every act, anyone else the acts given to it.</summary>
sealed class FakePermits : IPermits
{
    readonly HashSet<(string, string)> given = [];

    public void Give(Actor to, string act) => given.Add((to.Id, act));

    public bool Holds(Actor by, string act, string place = "machine") => by.Kind == ActorKind.Owner || given.Contains((by.Id, act));
}
