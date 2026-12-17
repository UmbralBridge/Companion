using System.Diagnostics;
using System.Security.Cryptography;
using UmbralBridge.Companion.Runtime;
using UmbralBridge.Companion.Security;

namespace UmbralBridge.Companion.PrivateAccess;

internal static class PrivateUpdate
{
    internal static string? BlockReason(AppUpdateState update, bool includeBetas = false)
    {
        if (!update.UpdateAvailable || update.Error is not null || !AppUpdateService.InChannel(update.LatestVersion, includeBetas)
            || !AppUpdateService.IsNewerVersion(update.LatestVersion, update.InstalledVersion)
            || update.AssetName is null || !AppUpdateService.MatchesAsset(update.DownloadUrl, update.LatestVersion, update.AssetName))
            return "Private.NoInstaller";
        try
        {
            if (update.AssetName != ForkRelease.InstallerName(update.LatestVersion))
                return "Private.NoInstaller";
            using var key = ForkRelease.ImportVerifier(Convert.FromBase64String(AppUpdateService.ReadSigningKey()));
            return null;
        }
        catch (PlatformNotSupportedException) { return "Private.Unsupported"; }
        catch (InvalidDataException) { return "Private.NoInstaller"; }
        catch (Exception) { return "Private.NoKey"; }
    }

    internal static void Launch(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = true
        }) ?? throw new InvalidOperationException("The installer did not start.");
    }

    // Keep the file locked against writes and replacement through the handoff to Windows.
    internal static async Task LaunchVerifiedAsync(string path, ForkRelease release, Action<string> launch, CancellationToken token)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await release.CopyVerifiedAsync(file, Stream.Null, token);
        token.ThrowIfCancellationRequested();
        if (release.Expires <= DateTimeOffset.UtcNow || Path.GetFileName(path) != release.Installer)
            throw new InvalidDataException("Expired or mismatched installer.");
        launch(path);
    }
}
