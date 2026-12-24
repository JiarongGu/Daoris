using Daoris.Extension;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

/// <summary>How this driver joins a start, from the build or from an installed copy of its folder.</summary>
public sealed class Grok : IExtension<IReadOnlyList<IDriver>>
{
    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(new GrokDriver(start.Clock));
}
