using Daoris.Kernel;

namespace Daoris.Extension;

/// <summary>What the record says of the native plugins in this home. Core service suites compile this declaration with the wiring.</summary>
public static partial class ExtensionProtocol
{
    /// <summary>The whole list, at each start and at every change. A reader keeps the latest.</summary>
    public const string Listed = "extension.listed@1";

    public static Service Member { get; } = new("extensions", [Listed], [], []);
}
