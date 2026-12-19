using Microsoft.UI.Xaml;

namespace UmbralBridge.WinUI;

public partial class App : Application
{
    private MainWindow? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow();
        window.Activate();
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--check-ui") >= 0)
            window.CheckPreview();
    }
}
