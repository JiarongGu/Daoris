using Daoris.Extension;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

/// <summary>How this driver joins a start, from the build or from an installed copy of its folder.</summary>
public sealed class Codex : IExtension<IReadOnlyList<IDriver>>
{
    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(new CodexDriver([], start.Clock));
}
