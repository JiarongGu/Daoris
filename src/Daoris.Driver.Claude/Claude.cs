using Daoris.Extension;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

/// <summary>How this driver joins a start, from the build or from an installed copy of its folder.</summary>
public sealed class Claude : IExtension<IReadOnlyList<IDriver>>
{
    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(new ClaudeDriver("", [], start.Clock));
}
