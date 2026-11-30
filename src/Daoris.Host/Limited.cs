using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Daoris.Host;

/// <summary>A file only the current user may read or write, so from the moment it exists.</summary>
static class Limited
{
    public static FileStream Create(string path)
    {
        if (OperatingSystem.IsWindows()) return CreateForUser(path);
        return new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
    }

    [SupportedOSPlatform("windows")]
    static FileStream CreateForUser(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(true, false);   // nothing inherited from the folder
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
        return FileSystemAclExtensions.Create(new FileInfo(path), FileMode.CreateNew, FileSystemRights.Write | FileSystemRights.ReadAttributes, FileShare.None, 4096, FileOptions.None, security);
    }
}
