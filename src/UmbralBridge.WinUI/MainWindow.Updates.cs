using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.Runtime;
using static UmbralBridge.Companion.Localization.Strings;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(12) };
    private async void CheckInBackground(object? sender, object? args)
    {
        if (updating || closed) return;
        var channel = saved.Betas;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await AppUpdateService.CheckAsync(VersionText, channel, cancellationToken: timeout.Token);
            if (!closed && !updating && channel == saved.Betas && result.UpdateAvailable && result.Error == null)
                UpdateHint.Text = string.Format(Get("About.UpdateHeading"), result.LatestVersion);
        }
        catch (Exception) { System.Diagnostics.Trace.WriteLine("Background update check unavailable"); }
    }

    private CancellationTokenSource? updateStop;
    private bool updating => updateStop != null;
    private static readonly string VersionText = System.Diagnostics.FileVersionInfo.GetVersionInfo(
        typeof(MainWindow).Assembly.Location).ProductVersion!.Split('+')[0];

    private void LocalizeUpdates()
    {
        Installed.Text = string.Format(Get("About.UpdateInstalled"), VersionText);
        CheckUpdate.Content = Get("About.CheckUpdates");
        Notes.Content = Get("About.UpdateReleaseNotesLink");
        UpdateHint.Text = Get("About.CheckUpdatesHint");
    }

    private async Task<bool> AskInstall(string message)
    {
        if (dialogOpen || closed || HasPendingChanges()) return false;
        ShowWindow();
        dialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                Title = "UmbralBridge", Content = message, PrimaryButtonText = Get("About.UpdateInstallNow"),
                CloseButtonText = Get("Private.Cancel"), DefaultButton = ContentDialogButton.Close
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally { dialogOpen = false; }
    }

    private async void CheckForUpdate(object sender, RoutedEventArgs args)
    {
        if (updating) return;
        if (HasPendingChanges()) { UpdateHint.Text = Get("Private.Unsaved"); return; }
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        updateStop = timeout;
        CheckUpdate.IsEnabled = ProfileChoice.IsEnabled = false;
        foreach (NavigationViewItem item in Nav.MenuItems) item.IsEnabled = false;
        Betas.IsEnabled = false;
        DirectoryInfo? staging = null;
        string? path = null;
        bool launched = false;
        try
        {
            UpdateHint.Text = PreviewText("Buscando actualizaciones…", "Checking for updates…");
            var update = await AppUpdateService.CheckAsync(VersionText, saved.Betas, cancellationToken: timeout.Token);
            if (closed) return;
            if (update.Error != null) { UpdateHint.Text = Get("About.UpdateCheckFailed"); return; }
            if (!update.UpdateAvailable)
            {
                UpdateHint.Text = PreviewText("Estás al día.", "Up to date.");
                return;
            }
            if (PrivateUpdate.BlockReason(update, saved.Betas) is string reason)
            {
                UpdateHint.Text = Get(reason);
                return;
            }
            UpdateHint.Text = string.Format(Get("About.UpdateHeading"), update.LatestVersion);
            if (!await AskInstall(UpdateHint.Text + " " + PreviewText("¿Descargar, verificar e instalar?", "Download, verify and install?"))) return;
            UpdateHint.Text = Get("Private.Verifying");
            staging = Directory.CreateTempSubdirectory("UmbralBridge-");
            var verified = await AppUpdateService.DownloadVerifiedAsync(update, staging.FullName, null, timeout.Token);
            path = verified.Path;
            timeout.Token.ThrowIfCancellationRequested();
            await PrivateUpdate.LaunchVerifiedAsync(path, verified.Release, PrivateUpdate.Launch, timeout.Token);
            launched = true;
            ExitForInstaller();
        }
        catch (Exception error)
        {
            if (!closed) UpdateHint.Text = Get(error is OperationCanceledException or System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }
                ? "Private.Cancelled" : "Private.InstallFailed");
        }
        finally
        {
            updateStop = null;
            if (!launched)
            {
                try { if (path != null) File.Delete(path); staging?.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (!closed)
            {
                foreach (NavigationViewItem item in Nav.MenuItems) item.IsEnabled = true;
                CheckUpdate.IsEnabled = Betas.IsEnabled = true;
                ProfileChoice.IsEnabled = session == null;
            }
        }
    }
}