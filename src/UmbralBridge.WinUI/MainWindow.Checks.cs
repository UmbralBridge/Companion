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
            double scale = Root.XamlRoot.RasterizationScale;
            uint dpi = GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id));
            Console.WriteLine($"DPI={dpi}, XAML={scale}");
            Require(Math.Abs(dpi / 96d - scale) < 0.01, "DPI mismatch");
            async Task Snapshot(string name)
            {
                await Task.Delay(600);
                double Left(FrameworkElement element) =>
                    element.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point()).X;
                Console.WriteLine($"{name}: {Root.ActualWidth} x {Root.ActualHeight}, pane={Nav.IsPaneOpen}, heading={Left(Heading)}, right={Left(Save) + Save.ActualWidth}");
                var image = new RenderTargetBitmap();
                await image.RenderAsync(Root);
                Console.WriteLine($"Pixels: {image.PixelWidth} x {image.PixelHeight}");
                Require(Math.Abs(image.PixelWidth - Root.ActualWidth * scale) <= 1, "Native resolution");
                var pixels = await image.GetPixelsAsync();
                using var file = File.Create(Path.Combine(outputDirectory.FullName, $"WinUI-{name}.png"));
                using var output = file.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)image.PixelWidth, (uint)image.PixelHeight, dpi, dpi, pixels.ToArray());
                await encoder.FlushAsync();
                double bottom = Save.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point()).Y + Save.ActualHeight;
                Require(Math.Abs(Root.ActualHeight - bottom - 21) <= 1, "Footer margin");
                Require(Math.Abs(Left(Save) + Save.ActualWidth - Left(Appearance) - Appearance.ActualWidth) <= 1,
                    "Header and footer right edges");
                Require(MinuteEditor is { TextAlignment: TextAlignment.Center } editor &&
                    editor.ActualWidth == Minutes.ActualWidth && Minutes.ActualWidth == 48, "Minute field");
                Require(Math.Abs(Left(Heading) - Left(Scroll) - 26) < 3, "Unexpected content offset");
                foreach (var control in new FrameworkElement[] { Appearance, LanguageChoice, Plus, Hold, Save })
                    Require(Left(control) >= Left(Scroll) && Left(control) + control.ActualWidth <= Root.ActualWidth,
                        $"{control.Name} outside viewport");
            }
            foreach (var theme in new[] { ElementTheme.Dark, ElementTheme.Light })
            {
                Root.RequestedTheme = theme;
                ThemeLabel.Text = theme == ElementTheme.Dark ? "Oscuro" : "Claro";
                Minutes.Value = theme == ElementTheme.Dark ? 240 : 5;
                await Snapshot(theme.ToString());
                Require(Root.ActualTheme == theme && Audio.IsOn, "Theme preserves draft");
            }
            Root.RequestedTheme = ElementTheme.Dark;
            ThemeLabel.Text = "Oscuro";
            var original = AppWindow.Size;
            Nav.IsPaneOpen = false;
            await Snapshot("Collapsed");
            Require(!Nav.IsPaneOpen, "Collapse navigation");
            var presenter = (Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter;
            presenter.Maximize();
            await Snapshot("Maximized");
            presenter.Restore();
            await Task.Delay(400);
            AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(540 * scale), (int)(420 * scale)));
            await Snapshot("Compact");
            Require(Nav.DisplayMode == Microsoft.UI.Xaml.Controls.NavigationViewDisplayMode.Compact, "Icon rail");
            Scroll.ChangeView(null, Scroll.ScrollableHeight, null, true);
            await Task.Delay(300);
            double saveTop = Save.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point()).Y;
            Require(saveTop >= DragArea.ActualHeight && saveTop + Save.ActualHeight <= Root.ActualHeight,
                "Save unreachable in compact window");
            Scroll.ChangeView(null, 0, null, true);
            AppWindow.Resize(original);
            await Task.Delay(400);
            Nav.IsPaneOpen = true;
            await Snapshot("Restored");
            Require(Nav.IsPaneOpen && Audio.IsOn, "Reopen pane and preserve draft");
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
