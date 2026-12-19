using Microsoft.UI.Xaml;

namespace UmbralBridge.WinUI;

public partial class App : Application
{
    private MainWindow? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        bool check = Array.IndexOf(Environment.GetCommandLineArgs(), "--check-ui") >= 0;
        string folder = check ? Directory.CreateTempSubdirectory("UmbralBridge-Preview-").FullName :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UmbralBridge", "WinUI-Preview");
        window = new MainWindow(folder, check ? "Checks\\" + Guid.NewGuid().ToString("N") : "Preview");
        window.Activate();
        if (check) window.CheckPreview(folder);
    }
}
