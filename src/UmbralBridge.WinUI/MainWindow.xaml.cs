using System;
using Microsoft.UI;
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
    private bool sendWindow = true, sendMedia = true;
    private record Settings(int Language, bool Startup, int Minutes, bool Music, bool Audio,
        bool Hold, bool Betas, bool SendWindow, bool SendMedia);
    private Settings? saved;

    public MainWindow()
    {
        InitializeComponent();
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
        saved = Read();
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

    private Settings Read() => new(LanguageChoice.SelectedIndex, Startup.IsOn, (int)Minutes.Value,
        Music.IsOn, Audio.IsOn, Hold.IsOn, Betas.IsOn, sendWindow, sendMedia);

    private void Changed(object? sender = null, object? args = null)
    {
        if (!ready) return;
        bool valid = double.IsFinite(Minutes.Value) && Minutes.Value == Math.Truncate(Minutes.Value)
            && Minutes.Value >= Minutes.Minimum && Minutes.Value <= Minutes.Maximum;
        Minus.IsEnabled = valid && Minutes.Value > Minutes.Minimum;
        Plus.IsEnabled = valid && Minutes.Value < Minutes.Maximum;
        Save.IsEnabled = valid && saved != Read();
        Status.Text = !valid ? "Escribe entre 1 y 240 minutos enteros." :
            Save.IsEnabled ? "Cambios pendientes en la vista previa." : "Los cambios solo duran hasta cerrar esta ventana.";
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
        saved = Read();
        Changed();
        Status.Text = "Preferencias guardadas en memoria hasta cerrar la ventana.";
    }

    private void ToggleConnection(object sender, RoutedEventArgs args)
    {
        connected = !connected;
        Simulate.Content = connected ? "Finalizar simulación" : "Simular conexión";
        ConnectionState.Text = connected ? "Conexión simulada." : "Simulación finalizada.";
    }

    private async void OpenPrivacy(object sender, RoutedEventArgs args)
    {
        var window = new ToggleSwitch { Header = "Enviar títulos de ventanas activas", IsOn = sendWindow };
        var media = new ToggleSwitch { Header = "Enviar títulos multimedia", IsOn = sendMedia };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(window);
        panel.Children.Add(media);
        panel.Children.Add(new TextBlock { Text = "Simulación local. Las reglas de tu instalación permanecen intactas.",
            TextWrapping = TextWrapping.Wrap });
        var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = "Privacidad y reglas locales", Content = panel, PrimaryButtonText = "Aplicar", CloseButtonText = "Cancelar" };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        sendWindow = window.IsOn;
        sendMedia = media.IsOn;
        Changed();
    }
}
