using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using UmbralBridge.Companion.Localization;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace UmbralBridge.WinUI;

internal sealed class NativeTray : IDisposable
{
    private const uint Callback = 0x8052;
    private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly SubclassProc callback;
    private readonly FrameworkElement root;
    private readonly Action open, exit;
    private readonly Action<bool, uint> endSession;
    private readonly Window menu = new();
    private readonly StackPanel panel = new() { Padding = new Thickness(6), Spacing = 2 };
    private readonly Button launch, quit;
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(4) };
    private IconData data;
    private bool disposed;
    internal bool Visible { get; private set; }
    internal bool MenuVisible => menu.AppWindow.IsVisible;
    internal ElementTheme Theme => panel.ActualTheme;

    internal NativeTray(Window owner, FrameworkElement root, Action<bool, uint> endSession, Action open, Action exit)
    {
        this.root = root;
        this.endSession = endSession;
        this.open = open;
        this.exit = exit;
        data = new IconData { Size = (uint)Marshal.SizeOf<IconData>(), Owner = WindowNative.GetWindowHandle(owner),
            Id = 1, Flags = 1 | 2 | 4 | 128, Message = Callback, Tip = "UmbralBridge", Version = 4 };
        callback = OnMessage;
        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        menu.AppWindow.SetPresenter(presenter);
        menu.AppWindow.IsShownInSwitchers = false;
        menu.Content = panel;
        launch = AddButton("\uE8A7", open);
        quit = AddButton("\uE7E8", exit);
        menu.Activated += (_, e) => { if (!disposed && e.WindowActivationState == WindowActivationState.Deactivated) Hide(); };
        menu.AppWindow.Closing += (_, e) => { if (!disposed) { e.Cancel = true; Hide(); } };
        panel.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(KeyDown), true);
        if (!SetWindowSubclass(data.Owner, callback, Callback, 0)) return;
        retry.Tick += (_, _) => Refresh();
        root.ActualThemeChanged += ThemeChanged;
        Refresh();
    }

    private Button AddButton(string glyph, Action action)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        row.Children.Add(new TextBlock());
        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 38, CornerRadius = new CornerRadius(6) };
        button.Click += (_, _) => { Hide(); action(); };
        panel.Children.Add(button);
        return button;
    }

    private void KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape) Hide();
        else if (e.Key is VirtualKey.Up or VirtualKey.Down)
            (launch.FocusState == FocusState.Unfocused ? launch : quit).Focus(FocusState.Keyboard);
        else return;
        e.Handled = true;
    }

    private void ThemeChanged(FrameworkElement sender, object args) => Refresh();

    private void Refresh()
    {
        if (disposed) return;
        panel.RequestedTheme = root.ActualTheme;
        var resources = Application.Current.Resources.ThemeDictionaries;
        var palette = (ResourceDictionary)resources[panel.RequestedTheme == ElementTheme.Dark ? "Default" : "Light"];
        panel.Background = (Brush)palette["RailBrush"];
        foreach (var button in new[] { launch, quit })
            ((FontIcon)((StackPanel)button.Content).Children[0]).Foreground = (Brush)palette["BrandBrush"];
        var file = root.ActualTheme == ElementTheme.Dark ? "umbralbridge-dark.ico" : "umbralbridge.ico";
        var icon = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", file), 1, 32, 32, 16);
        if (icon != 0)
        {
            if (data.Icon != 0) DestroyIcon(data.Icon);
            data.Icon = icon;
        }
        Visible = data.Icon != 0 && (Notify(1, ref data) || Notify(0, ref data));
        if (Visible) { Notify(4, ref data); retry.Stop(); }
        else retry.Start();
    }

    private nint OnMessage(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint context)
    {
        if (!disposed && msg == 0x16) endSession(w != 0, unchecked((uint)l));
        if (!disposed && msg == taskbarCreated && msg != 0)
            root.DispatcherQueue.TryEnqueue(Refresh);
        if (!disposed && msg == Callback)
        {
            int kind = (int)(l & 65535);
            var point = new PointInt32((short)w, (short)(w >> 16));
            root.DispatcherQueue.TryEnqueue(() =>
            {
                if (disposed) return;
                if (kind == 0x7b) Show(point);
                else if (kind is 0x400 or 0x401) open();
            });
            return 0;
        }
        return DefSubclassProc(hwnd, msg, w, l);
    }

    internal void Show(PointInt32 point)
    {
        foreach (var button in new[] { launch, quit })
        {
            var label = Strings.Get(button == launch ? "Tray.Open" : "Tray.Exit");
            ((TextBlock)((StackPanel)button.Content).Children[1]).Text = label;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        }
        var area = DisplayArea.GetFromPoint(point, DisplayAreaFallback.Nearest).WorkArea;
        var app = menu.AppWindow;
        app.Move(new PointInt32(Math.Clamp(point.X, area.X, area.X + area.Width - 1),
            Math.Clamp(point.Y, area.Y, area.Y + area.Height - 1)));
        var hwnd = WindowNative.GetWindowHandle(menu);
        double scale = GetDpiForWindow(hwnd) / 96d;
        panel.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        int width = Math.Min(area.Width, (int)Math.Ceiling(Math.Max(200, panel.DesiredSize.Width) * scale));
        int height = Math.Min(area.Height, (int)Math.Ceiling(Math.Max(92, panel.DesiredSize.Height) * scale));
        app.MoveAndResize(new RectInt32(Math.Clamp(point.X - width / 2, area.X, area.X + area.Width - width),
            Math.Clamp(point.Y - height, area.Y, area.Y + area.Height - height), width, height));
        app.Show();
        menu.Activate();
        SetForegroundWindow(hwnd);
        launch.Focus(FocusState.Keyboard);
    }

    internal void Hide() => menu.AppWindow.Hide();

    public void Dispose()
    {
        disposed = true;
        retry.Stop();
        root.ActualThemeChanged -= ThemeChanged;
        Notify(2, ref data);
        RemoveWindowSubclass(data.Owner, callback, Callback);
        if (data.Icon != 0) DestroyIcon(data.Icon);
        menu.Close();
        Visible = false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Owner;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    private delegate nint SubclassProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint context);
    [DllImport("shell32", EntryPoint = "Shell_NotifyIconW")] private static extern bool Notify(uint op, ref IconData data);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint context);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint LoadImage(nint module, string path, uint type, int w, int h, uint flags);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint hwnd);
}
