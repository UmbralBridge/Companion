using System;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    // Explicit smoke test for this isolated preview. Never touches Companion settings.
    internal async void CheckPreview()
    {
        try
        {
            var outputDirectory = Directory.CreateTempSubdirectory("UmbralBridge-Preview-");
            Console.WriteLine(outputDirectory.FullName);
            await Task.Delay(700);
            void Require(bool condition, string step)
            {
                if (!condition) throw new InvalidOperationException(step);
            }
            Require(!Save.IsEnabled && Minutes.Value == 5, "Initial state");
            Minutes.Value = 1;
            Require(!Minus.IsEnabled && Plus.IsEnabled && Save.IsEnabled, "Minimum");
            Minutes.Value = 240;
            Require(Minus.IsEnabled && !Plus.IsEnabled, "Maximum");
            Minutes.Value = 5;
            Require(!Save.IsEnabled, "Restore initial value");
            Nav.SelectedItem = Nav.MenuItems[0];
            Require(Connection.Visibility == Visibility.Visible, "Connection");
            Nav.SelectedItem = Nav.MenuItems[2];
            Require(Updates.Visibility == Visibility.Visible, "Updates");
            Nav.SelectedItem = Nav.MenuItems[1];
            Require(Preferences.Visibility == Visibility.Visible, "Preferences");
            Audio.IsOn = true;
            Require(Save.IsEnabled, "Changed draft");
            foreach (var theme in new[] { ElementTheme.Dark, ElementTheme.Light })
            {
                Root.RequestedTheme = theme;
                ThemeLabel.Text = theme == ElementTheme.Dark ? "Oscuro" : "Claro";
                await Task.Delay(600);
                Require(Root.ActualTheme == theme && Audio.IsOn, "Theme preserves draft");
                var image = new RenderTargetBitmap();
                await image.RenderAsync(Root);
                var pixels = await image.GetPixelsAsync();
                using var file = File.Create(Path.Combine(outputDirectory.FullName, $"WinUI-{theme}.png"));
                using var output = file.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)image.PixelWidth, (uint)image.PixelHeight, 96, 96, pixels.ToArray());
                await encoder.FlushAsync();
            }
            CommitDraft();
            Require(!Save.IsEnabled, "Save preview");
        }
        catch (Exception error)
        {
            Environment.ExitCode = 1;
            Console.Error.WriteLine(error);
        }
        finally { Close(); }
    }
}
