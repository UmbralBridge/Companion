using System;
using Microsoft.UI;
using UmbralBridge.Companion.Localization;
using UmbralBridge.Companion.PrivateAccess;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow : Window
{
    private bool ready;
    private bool connected;
    private readonly PreviewProfile profile;
    private readonly string[] languages = [Strings.SystemLanguage, .. Strings.AvailableLanguages];
    private PreviewSettings saved = PreviewSettings.Default;
    private PrivateRules rules = PrivateRules.Default;
    private bool readFailed;

    internal MainWindow(string folder)
    {
        InitializeComponent();
        profile = new PreviewProfile(folder);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragArea);
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96d;
        SetMinimumSize(scale);
        int width = Math.Min(area.Width, (int)(990 * scale));
        int height = Math.Min(area.Height, (int)(760 * scale));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2, width, height));
        Root.ActualThemeChanged += (_, _) => ApplyTheme();
        Root.Loaded += (_, _) =>
        {
            ApplyTheme();
            Root.XamlRoot.Changed += (root, _) => SetMinimumSize(root.RasterizationScale);
        };
        Nav.SelectedItem = Nav.MenuItems[1];
        try { saved = profile.Load(); }
        catch (Exception) { readFailed = true; }
        ApplySettings(saved);
        AppWindow.Closing += ConfirmClose;
        ready = true;
        Changed();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private void SetMinimumSize(double scale)
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        int width = (int)Math.Ceiling(540 * scale);
        int height = (int)Math.Ceiling(420 * scale);
        if (presenter.PreferredMinimumWidth != width) presenter.PreferredMinimumWidth = width;
        if (presenter.PreferredMinimumHeight != height) presenter.PreferredMinimumHeight = height;
    }

    private void ApplyTheme()
    {
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        var icon = dark ? "dark-icon.svg" : "light-icon.svg";
        Logo.Source = new SvgImageSource(new Uri($"ms-appx:///Assets/{icon}"));
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
    }

    private void SetTheme(object sender, RoutedEventArgs args)
    {
        var item = (MenuFlyoutItem)sender;
        Root.RequestedTheme = Enum.Parse<ElementTheme>((string)item.Tag);
        ThemeLabel.Text = item.Text;
        Changed();
    }

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || Heading is null) return;
        Heading.Text = (string)item.Content;
        Connection.Visibility = ReferenceEquals(item, Nav.MenuItems[0]) ? Visibility.Visible : Visibility.Collapsed;
        Preferences.Visibility = ReferenceEquals(item, Nav.MenuItems[1]) ? Visibility.Visible : Visibility.Collapsed;
        Updates.Visibility = ReferenceEquals(item, Nav.MenuItems[2]) ? Visibility.Visible : Visibility.Collapsed;
        Scroll.ChangeView(null, 0, null);
    }

    private PreviewSettings Read() => new(languages[LanguageChoice.SelectedIndex], Startup.IsOn,
        (int)Minutes.Value, Music.IsOn, Audio.IsOn, Betas.IsOn, Root.RequestedTheme, rules);

    private void ApplySettings(PreviewSettings settings)
    {
        Strings.Language = settings.Language;
        LanguageChoice.ItemsSource = languages.Select(code => code == Strings.SystemLanguage ?
            Strings.Get("General.SystemLanguage") : Strings.GetDisplayName(code)).ToArray();
        LanguageChoice.SelectedIndex = Array.IndexOf(languages, settings.Language);
        Startup.IsOn = settings.Startup;
        Music.IsOn = settings.Music;
        Audio.IsOn = settings.Audio;
        Minutes.Value = settings.Minutes;
        Betas.IsOn = settings.Betas;
        rules = settings.Rules;
        Root.RequestedTheme = settings.Theme;
        Localize();
    }

    private static string PreviewText(string spanish, string english) =>
        Strings.Language == "es" ? spanish : english;

    private bool HasPendingChanges() => !readFailed &&
        (!double.IsFinite(Minutes.Value) || Minutes.Value != saved.Minutes || !saved.Matches(Read()));

    private bool allowClose;
    private async void ConfirmClose(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (allowClose) return;
        if (dialogOpen) { args.Cancel = true; return; }
        if (!HasPendingChanges()) return;
        args.Cancel = true;
        dialogOpen = true;
        try
        {
            var prompt = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
                Title = PreviewText("¿Descartar los cambios?", "Discard changes?"),
                Content = Strings.Get("Private.Unsaved"),
                PrimaryButtonText = PreviewText("Descartar", "Discard"),
                CloseButtonText = Strings.Get("Private.Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await prompt.ShowAsync() == ContentDialogResult.Primary)
            {
                allowClose = true;
                Close();
            }
        }
        finally { dialogOpen = false; }
    }

    private void Localize()
    {
        string[] tabs = ["ConnectionTab", "PreferencesTab", "UpdatesTab"];
        for (int i = 0; i < tabs.Length; i++)
            ((NavigationViewItem)Nav.MenuItems[i]).Content = Strings.Get("Private." + tabs[i]);
        Heading.Text = (string)((NavigationViewItem)Nav.SelectedItem).Content;
        LanguageCaption.Text = Strings.Get("General.Language");
        StartupCaption.Text = Strings.Get("General.AutoStart");
        IdleCaption.Text = Strings.Get("Private.Idle").Split('(')[0].TrimEnd();
        MusicCaption.Text = Strings.Get("Private.Music");
        AudioCaption.Text = Strings.Get("Private.AudioFallback");
        HoldCaption.Text = Strings.Get("Private.Hold");
        RulesCaption.Text = Strings.Get("Private.Rules");
        BetasCaption.Text = Strings.Get("Private.IncludeBetas");
        Save.Content = Strings.Get("Private.SaveSettings");
        ActivityTitle.Text = PreviewText("Actividad", "Activity");
        ChannelTitle.Text = PreviewText("Canal de actualizaciones", "Update channel");
        UpdateHint.Text = PreviewText("La vista previa no busca ni instala actualizaciones.", "This preview does not check for or install updates.");
        PreviewLabel.Text = PreviewText("Vista previa", "Preview");
        ServerField.Header = Strings.Get("Private.Server");
        DemoNotice.Title = PreviewText("Sin conexión real", "Offline preview");
        DemoNotice.Message = PreviewText("Los datos de esta demostración son ficticios.", "This demonstration uses sample data.");
        UpdateSimulation();
        SystemTheme.Text = PreviewText("Sistema", "System");
        LightTheme.Text = PreviewText("Claro", "Light");
        DarkTheme.Text = PreviewText("Oscuro", "Dark");
        ThemeLabel.Text = Root.RequestedTheme switch { ElementTheme.Light => LightTheme.Text, ElementTheme.Dark => DarkTheme.Text, _ => SystemTheme.Text };
    }

    private void Changed(object? sender = null, object? args = null)
    {
        if (!ready) return;
        bool valid = double.IsFinite(Minutes.Value) && Minutes.Value == Math.Truncate(Minutes.Value)
            && Minutes.Value >= Minutes.Minimum && Minutes.Value <= Minutes.Maximum;
        Minus.IsEnabled = valid && Minutes.Value > Minutes.Minimum;
        Plus.IsEnabled = valid && Minutes.Value < Minutes.Maximum;
        Save.IsEnabled = !readFailed && valid && !saved.Matches(Read());
        if (readFailed) { Status.Text = Strings.Get("Private.StorageError"); return; }
        Status.Text = !valid ? PreviewText("Escribe entre 1 y 240 minutos enteros.", "Enter a whole number from 1 to 240.") :
            Save.IsEnabled ? Strings.Get("Private.Unsaved") : PreviewText("Perfil de prueba local. Sin efecto en Companion instalado.", "Local preview. The installed Companion is unaffected.");
    }

    // The WinUI NumberBox template hosts the editable text in InputBox.
    private TextBox? MinuteEditor =>
        (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(Minutes, 0) as FrameworkElement)?
            .FindName("InputBox") as TextBox;

    private void CenterMinutes(object sender, RoutedEventArgs args)
    {
        if (MinuteEditor is not { } editor) return;
        editor.MinWidth = 0;
        editor.TextAlignment = TextAlignment.Center;
    }

    private void MinutesChanged(NumberBox sender, NumberBoxValueChangedEventArgs args) => Changed();
    private void Decrease(object sender, RoutedEventArgs args) => Minutes.Value--;
    private void Increase(object sender, RoutedEventArgs args) => Minutes.Value++;

    private void SavePreview(object sender, RoutedEventArgs args) => CommitDraft();

    private void CommitDraft()
    {
        if (!Save.IsEnabled) return;
        var draft = Read();
        try { profile.Save(draft); }
        catch (Exception) { Status.Text = Strings.Get("Private.StorageError"); return; }
        saved = draft;
        ready = false;
        ApplySettings(saved);
        ready = true;
        Changed();
        Status.Text = Strings.Get("Private.SettingsSaved");
    }

    private void ToggleConnection(object sender, RoutedEventArgs args)
    {
        connected = !connected;
        UpdateSimulation();
    }

    private void UpdateSimulation()
    {
        Simulate.Content = connected ? PreviewText("Finalizar simulación", "Stop simulation") : PreviewText("Simular conexión", "Simulate connection");
        ConnectionState.Text = connected ? PreviewText("Conexión simulada.", "Simulated connection.") : PreviewText("Simulación detenida.", "Simulation stopped.");
    }

}
