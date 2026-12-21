using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UmbralBridge.Companion.PrivateAccess;
using static UmbralBridge.Companion.Localization.Strings;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    internal const string CredentialRoot = @"Software\UmbralBridge\WinUI3\";
    private PrivateProfile credentials = null!;
    private CancellationTokenSource? session;
    private PrivateClient? client;
    private bool paired, credentialError, closed;
    private string statusKey = "Private.Disconnected";

    private void LocalizeConnection()
    {
        PairingCode.Header = Get("Private.Code");
        RememberDevice.Content = PreviewText("Recordar y reconectar al iniciar", "Remember and reconnect at startup");
        SharingHint.Text = Get("Private.Hint") + " " + PreviewText(
            "Usa solo un servidor de confianza. Puede controlar la reproducción y bloquear el PC. Revisa Privacidad antes de conectar.",
            "Only connect to a trusted server. It can control playback and lock this PC. Review privacy before connecting.");
        ForgetButton.Content = Get("Private.Forget");
        RenderConnection();
    }

    private void RestoreConnection()
    {
        try
        {
            ServerField.Text = credentials.SavedServer ?? "";
            paired = credentials.HasCredential;
            RememberDevice.IsChecked = paired;
            credentialError = false;
        }
        catch (Exception)
        {
            credentialError = true;
            statusKey = "Private.StorageError";
        }
        RenderConnection();
    }

    private void RenderConnection()
    {
        bool busy = session != null;
        if (readFailed) statusKey = "Private.StorageError";
        ProfileChoice.IsEnabled = !busy && !updating;
        ServerField.IsReadOnly = busy || paired;
        PairingCode.Visibility = RememberDevice.Visibility =
            busy || paired || credentialError ? Visibility.Collapsed : Visibility.Visible;
        ForgetButton.Visibility = paired || credentialError ? Visibility.Visible : Visibility.Collapsed;
        ForgetButton.IsEnabled = !busy;
        ConnectButton.IsEnabled = busy ? !session!.IsCancellationRequested : !readFailed && !credentialError;
        ConnectButton.Content = Get(busy ? "Private.Stop" : "Private.Connect");
        bool disconnected = statusKey == "Private.Disconnected" && !busy;
        ConnectionNotice.Title = Get(disconnected ? "Private.SessionDisconnected" : statusKey);
        ConnectionNotice.Severity = statusKey switch
        {
            "Private.Sharing" => InfoBarSeverity.Success,
            "Private.Disconnected" or "Private.Wait" or "Private.Forgotten" => InfoBarSeverity.Informational,
            _ => InfoBarSeverity.Warning
        };
        ConnectionNotice.Message = busy ? Get("Private.PermissionsHint") : paired ? Get("Private.Saved")
            : disconnected ? Get("Private.SessionOptional") : "";
        ConnectionState.Text = busy ? "" : PreviewText(
            "Cerrar la ventana mantiene la sesión en la bandeja. Usa Salir para finalizarla.",
            "Closing hides the window. Use Exit in the tray to end the session.");
    }

    private void StopSession()
    {
        if (session is null || session.IsCancellationRequested) return;
        client?.Disconnect("manual");
        session.Cancel();
    }

    private async void ToggleConnection(object sender, RoutedEventArgs args)
    {
        if (session != null)
        {
            StopSession();
            RenderConnection();
            return;
        }
        await StartSessionAsync();
    }

    private async Task StartSessionAsync()
    {
        if (session != null || closed || readFailed || credentialError) return;
        if (HasPendingChanges())
        {
            statusKey = "Private.Unsaved";
            RenderConnection();
            return;
        }
        string address = ServerField.Text.Trim();
        string code = PairingCode.Password.Trim();
        PairingCode.Password = "";
        bool resume = paired;
        bool remember = RememberDevice.IsChecked == true;
        bool storageFailed = false;
        using var stop = new CancellationTokenSource();
        session = stop;
        statusKey = "Private.Wait";
        try
        {
            try { _ = PrivateClient.Endpoint(address); }
            catch (Exception e) when (e is UriFormatException or ArgumentException)
            {
                statusKey = "Private.UrlInvalid";
                return;
            }
            string token = "";
            if (resume)
            {
                try { token = credentials.TokenFor(address) ?? ""; }
                catch (Exception) { statusKey = "Private.StorageError"; return; }
                if (!PrivateClient.IsHex(token, 64)) { statusKey = "Private.UrlPaired"; return; }
                code = "";
            }
            else if (!PrivateClient.IsHex(code, 32))
            {
                statusKey = "Private.CodeRequired";
                return;
            }

            void SaveCredential(string secret)
            {
                resume = true;
                if (!remember || stop.IsCancellationRequested || closed) return;
                try
                {
                    credentials.SaveConnection(address, secret);
                    paired = true;
                }
                catch (Exception) { storageFailed = true; }
            }

            void Report(bool online)
            {
                if (closed || stop.IsCancellationRequested) return;
                string next = online ? "Private.Sharing" : "Private.Retrying";
                if (statusKey == next) return;
                statusKey = next;
                RenderConnection();
                if (storageFailed) ConnectionState.Text = Get("Private.StorageError");
            }

            RenderConnection();
#if UMBRAL_ADAPTERS
            using var active = new PrivateClient { Vlc = bindings };
#else
            using var active = new PrivateClient();
#endif
#if DEBUG
            configureTestClient?.Invoke(active);
#endif
            client = active;
            var running = active.RunAsync(address, token, code, SaveCredential, Report,
                () => (Hold.IsOn, saved.Music, saved.Audio, saved.Minutes, saved.Rules), stop.Token);
            token = code = "";
            await running;
            statusKey = "Private.Disconnected";
        }
        catch (Exception error)
        {
            statusKey = stop.IsCancellationRequested ? "Private.Disconnected" : PrivateClient.ErrorKey(error, resume);
        }
        finally
        {
            client = null;
            session = null;
            if (!closed) RenderConnection();
        }
    }

    private async void ForgetConnection(object sender, RoutedEventArgs args)
    {
        if (session != null || dialogOpen) return;
        dialogOpen = true;
        try
        {
            var prompt = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                Title = Get("Private.Forget"), Content = PreviewText(
                    "Se eliminará la credencial local de WinUI. Para revocar el acceso, desvincula el PC también en Home Assistant.",
                    "This deletes the local WinUI credential. Also unlink the PC in Home Assistant to revoke access."),
                PrimaryButtonText = Get("Private.Forget"), CloseButtonText = Get("Private.Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await prompt.ShowAsync() != ContentDialogResult.Primary || session != null) return;
            ClearCredential();
        }
        finally { dialogOpen = false; }
    }

    private void ClearCredential()
    {
        try
        {
            credentials.Forget();
            PairingCode.Password = "";
            statusKey = "Private.Forgotten";
            RestoreConnection();
        }
        catch (Exception) { statusKey = "Private.StorageError"; RenderConnection(); }
    }
}
