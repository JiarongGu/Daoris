using Daoris.Kernel;

namespace Daoris.Extension;

/// <summary>A service an extension attaches to the kernel beside the core's own, with the same handle Hal has (note 100). Its
/// declaration joins the charter, so its publications are its alone. It speaks to every other service on the bus. With its handle
/// it follows what others said, takes and schedules work, stands before their requests and calls, and opens further consumers of
/// its own while it runs. It needs no display.</summary>
public interface IService
{
    Service Member { get; }

    /// <summary>Called each time the record opens, with a fresh handle. Declare the groups it reads, then return its reading,
    /// which ends when the handle does. Keep nothing of the last opening: replay it from the record. A reading that throws or ends
    /// sooner is a failure, and this is called again after a pause, as the same consumer with another handle. Where the reading is
    /// several loops, let the first that fails end it, or nobody learns that one of them is gone. Services stand in the order of
    /// the list <see cref="IExtension{T}.Extend"/> returned, and so do the groups they intercept for.</summary>
    Task<Task> OpenAsync(Handle handle, CancellationToken until);
}
