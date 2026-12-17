using System.Diagnostics;
using UmbralBridge.Companion.Runtime;

namespace UmbralBridge.Companion.Security;

/// <summary>
/// Confirm the signed file is the installer of this release, even if the maintainer
/// accidentally approved a different executable under the expected asset name.
/// </summary>
internal static class InstallerIdentity
{
    // What Inno Setup writes for the installer: AppName, and "AppName Setup".
    private const string ProductName = AppIdentity.DisplayName;
    private const string Description = AppIdentity.DisplayName + " Setup";

    public static bool IsTheRelease(string path, string releaseTag, out string reason)
    {
        FileVersionInfo info;
        try
        {
            info = FileVersionInfo.GetVersionInfo(path);
        }
        catch (FileNotFoundException)
        {
            reason = "it is not there";
            return false;
        }

        return IsTheRelease(info.ProductName, info.FileDescription, info.ProductVersion, releaseTag, out reason);
    }

    internal static bool IsTheRelease(string? productName, string? description, string? version, string releaseTag, out string reason)
    {
        // The uninstaller's texts are padded with spaces; the installer's may be too.
        productName = productName?.Trim();
        description = description?.Trim();
        version = version?.Trim();

        if (!string.Equals(productName, ProductName, StringComparison.Ordinal)
            || !string.Equals(description, Description, StringComparison.Ordinal))
        {
            reason = $"it is \"{description}\" of \"{productName}\", not the installer of {ProductName}";
            return false;
        }

        if (string.IsNullOrEmpty(version) || !AppUpdateService.IsSameVersion(version, releaseTag))
        {
            reason = $"it is the installer of version \"{version}\", not of release {releaseTag}";
            return false;
        }

        reason = string.Empty;
        return true;
    }
}
