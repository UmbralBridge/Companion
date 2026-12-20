#if UMBRAL_ADAPTERS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.AdapterSdk;
using static UmbralBridge.Companion.Localization.Strings;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private readonly VlcBindings bindings = new();
    private List<LocalAdapter> packages = [];
    private bool rendering, active, removed;
    private volatile int revision;
    private string AdapterFolder => checking ? Path.Combine(dataRoot, "Adapters") : AdapterCatalog.Folder;
    private string RemovalFlag => Path.Combine(AdapterFolder, ".vlc-removed");
    private LocalAdapter? SelectedPackage
    {
        get
        {
            int index = AdapterList.SelectedIndex - 1;
            return index >= 0 && index < packages.Count ? packages[index] : null;
        }
    }
    private bool SelectedActive => active && SelectedPackage?.File == bindings.Selected?.File;

    private FileSystemWatcher? watcher;
    private readonly DispatcherTimer checkPlayers = new() { Interval = TimeSpan.FromSeconds(2) };

    private void RefreshPlayers()
    {
        if (bindings.RemoveExited() && SelectedActive) RenderInstances();
        if (!bindings.Configured) checkPlayers.Stop();
    }

    private readonly DispatcherTimer rescan = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private void QueueScan(object sender, FileSystemEventArgs args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (closed) return;
            rescan.Stop();
            rescan.Start();
        });
    }

    private void SetupAdapters()
    {
        AdapterTab.Visibility = Visibility.Visible;
        try { _ = VlcAdapter.Official; }
        catch (Exception)
        {
            CatalogStatus.Text = PreviewText("No se pudo verificar el paquete oficial de VLC. Reinstala Companion.",
                "The official VLC package could not be verified. Reinstall Companion.");
            AdapterGrid.Visibility = BrowseAdapters.Visibility = RefreshAdapters.Visibility = Visibility.Collapsed;
            return;
        }
        AdapterGrid.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 590;
            Grid.SetColumnSpan(AdapterList, narrow ? 2 : 1);
            Grid.SetColumnSpan(AdapterBox, narrow ? 2 : 1);
            Grid.SetRow(AdapterBox, narrow ? 1 : 0);
            Grid.SetColumn(AdapterBox, narrow ? 0 : 1);
            AdapterList.MaxHeight = narrow ? 148 : 360;
        };
        AdapterList.SelectionChanged += (_, _) => RenderAdapter();
        RefreshAdapters.Click += (_, _) => ScanAdapters();
        BrowseAdapters.Click += async (_, _) =>
        {
            try { await Windows.System.Launcher.LaunchFolderPathAsync(AdapterFolder); }
            catch (Exception) { AdapterMessage.Text = Get("Private.StorageError"); }
        };
        InstallVlc.Click += (_, _) =>
        {
            try
            {
                if (removed) File.Delete(RemovalFlag);
                else
                {
                    using var file = File.Open(RemovalFlag, FileMode.CreateNew, FileAccess.Write);
                    if (bindings.Selected == null) Revoke();
                }
                ScanAdapters();
            }
            catch (Exception) { AdapterMessage.Text = Get("Private.StorageError"); }
        };
        ActivateAdapter.Toggled += ToggleAdapter;
        BindVlc.Click += BindInstance;
        checkPlayers.Tick += (_, _) => RefreshPlayers();
        Closed += (_, _) => { watcher?.Dispose(); rescan.Stop(); Revoke(); };
        ScanAdapters();
        if (checking) return;
        rescan.Tick += (_, _) => { rescan.Stop(); ScanAdapters(); };
        try
        {
            if ((File.GetAttributes(AdapterFolder) & FileAttributes.ReparsePoint) != 0) return;
            watcher = new FileSystemWatcher(AdapterFolder) { IncludeSubdirectories = true };
            watcher.Created += QueueScan;
            watcher.Changed += QueueScan;
            watcher.Deleted += QueueScan;
            watcher.Renamed += QueueScan;
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception) { watcher?.Dispose(); watcher = null; }
    }

    private void LocalizeAdapters()
    {
        BrowseAdapters.Content = PreviewText("Abrir carpeta", "Open folder");
        RefreshAdapters.Content = PreviewText("Actualizar lista", "Refresh list");
        VlcInfo.Text = Get("Private.VlcInfo");
        VlcAlias.Header = PreviewText("Alias visible en Home Assistant", "Alias shown in Home Assistant");
        VlcPort.Header = Get("Private.VlcPort");
        VlcSecret.Header = Get("Private.VlcPassword");
        VlcControlLabel.Text = Get("Private.VlcControl");
        BindVlc.Content = Get("Private.VlcAdd");
        ActivateAdapter.Header = PreviewText("Activar para esta sesión", "Enable for this session");
        if (AdapterList.SelectedIndex >= 0) ScanAdapters();
    }

    private void Revoke()
    {
        revision++;
        checkPlayers.Stop();
        bindings.Reset();
        active = false;
    }

    private void ScanAdapters()
    {
        string? previous = SelectedPackage?.File;
        packages = AdapterCatalog.Scan(AdapterFolder, out int errors);
        removed = File.Exists(RemovalFlag);
        if (bindings.Selected is { } prior
            ? !packages.Any(p => p.File == prior.File && p.Digest == prior.Digest)
            : removed) Revoke();
        CatalogStatus.Text = PreviewText(
            $"Instalados · {packages.Count + (removed ? 0 : 1)}    Omitidos · {errors}",
            $"Installed · {packages.Count + (removed ? 0 : 1)}    Skipped · {errors}");
        AdapterList.Items.Clear();
        AdapterList.Items.Add(removed ? PreviewText("VLC · Disponible", "VLC · Available") : "VLC");
        foreach (var item in packages) AdapterList.Items.Add(item.Module.Manifest.Id);
        AdapterList.SelectedIndex = packages.FindIndex(p => p.File == previous) + 1;
    }

    private void RenderAdapter()
    {
        revision++;
        rendering = true;
        try
        {
            VlcSecret.Password = "";
            VlcAlias.Text = "";
            VlcControl.IsChecked = false;
            AdapterMessage.Text = "";
            var local = SelectedPackage;
            AdapterTitle.Text = local?.Module.Manifest.Id ?? "VLC";
            var manifest = local?.Module.Manifest ?? VlcAdapter.Official;
            var labels = manifest.Capabilities.Select(c => c switch
            {
                "observe" => PreviewText("Lectura", "Read"),
                "play" => PreviewText("Reanudar", "Resume"),
                "pause" => PreviewText("Pausar", "Pause"),
                _ => c
            });
            AdapterDescription.Text = (local == null ? PreviewText("Oficial", "Official") :
                PreviewText("Comunidad · Autor sin verificar", "Community · Unverified author")) +
                $" · {manifest.Version}\n{string.Join(" · ", labels)}" +
                (local == null ? "" : $"\n{Path.GetFileName(local.File)}\n{local.Digest}");
            InstallVlc.Visibility = local == null ? Visibility.Visible : Visibility.Collapsed;
            InstallVlc.Content = removed ? PreviewText("Instalar", "Install") : PreviewText("Desinstalar", "Uninstall");
            ActivateAdapter.Visibility = local == null && removed ? Visibility.Collapsed : Visibility.Visible;
            ActivateAdapter.IsOn = SelectedActive;
            VlcOptions.Visibility = SelectedActive ? Visibility.Visible : Visibility.Collapsed;
            VlcControl.IsEnabled = manifest.Capabilities.Any(c => c is "play" or "pause");
            RenderInstances();
        }
        finally { rendering = false; }
    }

    private void RenderInstances()
    {
        VlcInstances.Children.Clear();
        if (!SelectedActive) return;
        foreach (var (port, instance) in bindings.Instances)
        {
            var mode = instance.ControlAllowed ? PreviewText("Lectura y control", "Read and control") : Get("Private.VlcRead");
            VlcInstances.Children.Add(new TextBlock { Text = $"{instance.Alias} · {port} · {mode}", TextWrapping = TextWrapping.Wrap });
            var remove = new Button { Content = Get("Private.VlcRemove") };
            remove.Click += (_, _) => { bindings.Remove(port); RenderAdapter(); };
            VlcInstances.Children.Add(remove);
        }
    }

    private async void ToggleAdapter(object sender, RoutedEventArgs args)
    {
        if (rendering || dialogOpen) return;
        var local = SelectedPackage;
        if (!ActivateAdapter.IsOn) { Revoke(); RenderAdapter(); return; }
        if (local != null || bindings.Configured)
        {
            dialogOpen = true;
            var pending = revision;
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                    Title = AdapterTitle.Text,
                    Content = PreviewText("Se desconectarán las instancias anteriores. El módulo recibirá el estado, tipo de contenido y órdenes de VLC. No recibe títulos ni contraseñas.",
                        "Existing instances will be disconnected. The module receives VLC state, media type and commands. Titles and passwords stay private.") +
                        (local == null ? "" : "\n\n" + AdapterDescription.Text),
                    PrimaryButtonText = PreviewText("Activar", "Enable"), CloseButtonText = Get("Private.Cancel"),
                    DefaultButton = ContentDialogButton.Close
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || revision != pending || closed)
                { if (!closed) RenderAdapter(); return; }
                if (local != null && AdapterCatalog.Load(local.File).Digest != local.Digest) { ScanAdapters(); return; }
            }
            catch (Exception) { if (!closed) ScanAdapters(); return; }
            finally { dialogOpen = false; }
        }
        bindings.Reset(local);
        active = true;
        RenderAdapter();
    }

    private async void BindInstance(object sender, RoutedEventArgs args)
    {
        RefreshPlayers();
        int port = (int)VlcPort.Value;
        var secret = VlcSecret.Password;
        VlcSecret.Password = "";
        if (!SelectedActive || secret.Length == 0 || port != VlcPort.Value || port is < 1024 or > 65535 ||
            bindings.Instances.Count() >= 4 || bindings.Instances.Any(p => p.Key == port))
        { AdapterMessage.Text = Get("Private.VlcInvalid"); return; }
        int pending = revision;
        bool Valid() => revision == pending;
        var endpoint = new VlcTransport(port, secret);
        var alias = VlcAlias.Text.Trim();
        bool control = VlcControl.IsEnabled && VlcControl.IsChecked == true;
        BindVlc.IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            await endpoint.ReadAsync(VlcOperation.Observe, Valid, timeout.Token);
            if (!Valid()) return;
            if (endpoint.Pid <= 0 || bindings.Instances.Any(p => p.Value.Pid == endpoint.Pid)) throw new InvalidOperationException();
            bindings.Set(port, endpoint, control, alias);
            checkPlayers.Start();
            RenderAdapter();
        }
        catch (Exception error) { if (Valid()) AdapterMessage.Text = Get(VlcTransport.FailureKey(error)); }
        finally { if (!closed) BindVlc.IsEnabled = true; }
    }
}
#endif
