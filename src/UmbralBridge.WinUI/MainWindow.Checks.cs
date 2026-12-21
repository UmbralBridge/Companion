using System;
using System.IO;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.Runtime;
using Microsoft.Win32;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using static UmbralBridge.Companion.Localization.Strings;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private static async Task CaptureAsync(FrameworkElement element, string path, double dpi)
    {
        var image = new RenderTargetBitmap();
        await image.RenderAsync(element);
        if (Math.Abs(image.PixelWidth - element.ActualWidth * element.XamlRoot.RasterizationScale) > 1)
            throw new InvalidOperationException("Native resolution");
        var pixels = await image.GetPixelsAsync();
        using var file = File.Create(path);
        using var output = file.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            (uint)image.PixelWidth, (uint)image.PixelHeight, dpi, dpi, pixels.ToArray());
        await encoder.FlushAsync();
    }

    // Explicit smoke test for this isolated preview. Never touches Companion settings.
    internal async void CheckPreview(string folder)
    {
        try
        {
            var outputDirectory = new DirectoryInfo(folder);
            Console.WriteLine(outputDirectory.FullName);
            await Task.Delay(700);
            void Require(bool condition, string step)
            {
                if (!condition) throw new InvalidOperationException(step);
            }
            Require(!Save.IsEnabled && Minutes.Value == 5, "Initial state");
            Require(VersionText.Length > 0 && Installed.Text.Contains(VersionText), "Installed version");
            Require(AppUpdateService.ReadSigningKey().Length > 40, "Embedded updater key");
            string isolated = CredentialRoot + @"Checks\" + Guid.NewGuid().ToString("N");
            try
            {
                var original = new PrivateProfile(isolated);
                const string server = "https://example.invalid";
                var secret = new string('a', 64);
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(isolated))
                    key.SetValue("Remember", 0);
                original.SaveConnection(server, secret);
                if (!original.Remember) throw new InvalidOperationException("Remembered pairing was not restored.");
                original.SavePreferences(32, false, true);
                original.IncludeBetas = true;
                var slotsBefore = PrivateRules.Default.Slots;
                slotsBefore[1] = new LocalRule(RuleKind.Media, "test", "Movie");
                original.SaveRules(new PrivateRules(false, true, slotsBefore));
                var imported = ImportProfile(original, "es", false);
                var migrated = new PreviewProfile(Path.Combine(folder, "migration"));
                migrated.Save(imported);
                Require(migrated.Load().Matches(imported) && imported.Minutes == 32 && !imported.Music &&
                    imported.Audio && imported.Betas && !imported.Startup && !imported.Rules.SendWindow &&
                    imported.Rules.Slots[1] == slotsBefore[1] && original.TokenFor(server) == secret, "Profile migration");
            }
            finally { Registry.CurrentUser.DeleteSubKey(isolated, false); }
            StartDesktop(true, false);
            Require(tray?.Visible == true && !AppWindow.IsVisible, "Tray at login");
            ShowWindow();
            Require(AppWindow.IsVisible, "Restore from tray");
            Console.WriteLine("Migration, protected credential, tray, version and signing key passed.");
            Minutes.Value = 1;
            Require(!Minus.IsEnabled && Plus.IsEnabled && Save.IsEnabled, "Minimum");
            Minutes.Value = 240;
            Require(Minus.IsEnabled && !Plus.IsEnabled, "Maximum");
            Minutes.Value = 5;
            Require(!Save.IsEnabled, "Restore initial value");
            Nav.SelectedItem = Nav.MenuItems[0];
            Require(Connection.Visibility == Visibility.Visible, "Connection");
            Require(!paired && !credentialError, "Isolated credential profile");
            ServerField.Text = "http://example.invalid";
            PairingCode.Password = "bad";
            await StartSessionAsync();
            Require(statusKey == "Private.UrlInvalid" && PairingCode.Password == "", "HTTPS only");
            ServerField.Text = "https://example.invalid";
            await StartSessionAsync();
            Require(statusKey == "Private.CodeRequired" && session == null, "Missing code");
            ServerField.Text = "";
            // Keep manual screenshots reproducible across Windows display languages.
            UmbralBridge.Companion.Localization.Strings.Language = English;
            Localize();
            statusKey = "Private.Disconnected";
            RenderConnection();
            await Task.Delay(450);
            Require(ConnectionNotice.Title == Get("Private.SessionDisconnected") &&
                    ConnectionNotice.Message == Get("Private.SessionOptional"), "Personal session scope");
            await CaptureAsync(Root, Path.Combine(folder, "WinUI-Connection.png"), Root.XamlRoot.RasterizationScale * 96);
#if DEBUG
            await CheckLoopbackAsync();
#endif
#if UMBRAL_ADAPTERS
            Nav.SelectedItem = AdapterTab;
            Require(AdapterPage.Visibility == Visibility.Visible && AdapterList.Items.Count == 1, "Adapter navigation");
            Require(!VlcInfo.Text.StartsWith("Private.") && !string.IsNullOrEmpty(VlcInfo.Text), "Localized adapter controls");
            ActivateAdapter.IsOn = true;
            Require(active && VlcOptions.Visibility == Visibility.Visible, "VLC opt-in");
            foreach (var theme in new[] { ElementTheme.Dark, ElementTheme.Light })
            {
                Root.RequestedTheme = theme;
                await Task.Delay(400);
                await CaptureAsync(Root, Path.Combine(folder, $"Adapters-{theme}.png"), Root.XamlRoot.RasterizationScale * 96);
            }
            ActivateAdapter.IsOn = false;
            Require(!active && !bindings.Configured, "Disable");
            File.WriteAllText(RemovalFlag, "");
            ScanAdapters();
            Require(removed && ActivateAdapter.Visibility == Visibility.Collapsed, "Remove VLC");
            File.Delete(RemovalFlag);
            ScanAdapters();
            Require(!removed && !active && ActivateAdapter.Visibility == Visibility.Visible, "Restore disabled");
            Root.RequestedTheme = ElementTheme.Default;
            Console.WriteLine("Adapter navigation, grants, removal and restore passed.");
#endif
            Nav.SelectedItem = Nav.MenuItems[3];
            Require(Updates.Visibility == Visibility.Visible, "Updates");
            await Task.Delay(400);
            await CaptureAsync(Root, Path.Combine(folder, "WinUI-Updates.png"), Root.XamlRoot.RasterizationScale * 96);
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
                await CaptureAsync(Root, Path.Combine(folder, $"WinUI-{name}.png"), dpi);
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
                tray!.Show(new Windows.Graphics.PointInt32(500, 500));
                await Task.Delay(180);
                Require(tray.Visible && tray.MenuVisible && tray.Theme == theme, "Native tray theme");
                tray.Hide();
                Activate();
                Require(Root.ActualTheme == theme && Audio.IsOn, "Theme preserves draft");
            }
            Root.RequestedTheme = ElementTheme.Dark;
            ThemeLabel.Text = "Oscuro";
            var originalSize = AppWindow.Size;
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
            AppWindow.Resize(originalSize);
            await Task.Delay(400);
            Nav.IsPaneOpen = true;
            await Snapshot("Restored");
            Require(Nav.IsPaneOpen && Audio.IsOn, "Reopen pane and preserve draft");
            var dialog = CreateRulesDialog();
            var show = dialog.ShowAsync();
            await Task.Delay(600);
            var panel = (Microsoft.UI.Xaml.Controls.StackPanel)((Microsoft.UI.Xaml.Controls.ScrollViewer)dialog.Content).Content;
            Require(panel.Children.Count == 7, "Privacy switches and four rules");
            ((Microsoft.UI.Xaml.Controls.ToggleSwitch)panel.Children[0]).IsOn = false;
            dialog.Hide();
            await show;
            Require(rules.SendWindow, "Cancel privacy edits");
            var row = new RuleRow(rules.Slots[0], 1);
            row.Kind.SelectedIndex = (int)UmbralBridge.Companion.PrivateAccess.RuleKind.Foreground;
            Require(row.ReadRule() is null, "Reject missing pattern");
            row.Pattern.Text = "vlc.exe";
            row.Name.Text = "VLC";
            var slots = rules.Slots.ToArray();
            slots[0] = row.ReadRule()!;
            rules = new(false, false, slots);
            LanguageChoice.SelectedIndex = Array.IndexOf(languages, "en");
            Hold.IsOn = true;
            CommitDraft();
            var reloaded = new PreviewProfile(folder).Load();
            Require(reloaded.Matches(Read()) && reloaded.Language == "en" && Heading.Text == "Preferences",
                "Reload protected preferences and language");
            var report = reloaded.Rules.Report(true, "vlc", "hidden", "hidden", false);
            Require(report.Window == "" && report.Media == "" && report.Rules["rule_1"], "Privacy and local rule");
            Require(reloaded.Rules.Report(false, "vlc", "", "", false).Rules.Count == 0, "Locked session");
            try
            {
                profile.Save(reloaded with { Minutes = 241 });
                throw new InvalidOperationException("Accepted invalid minutes");
            }
            catch (InvalidDataException) { }
            Require(profile.Load().Matches(reloaded), "Invalid draft must not replace saved profile");
            Require(!Save.IsEnabled, "Save preview");
            var reopened = new MainWindow(folder, "Checks\\" + Guid.NewGuid().ToString("N"));
            try
            {
                reopened.Activate();
                await Task.Delay(500);
                Require(!reopened.readFailed && !reopened.Hold.IsOn && reopened.saved.Matches(reloaded)
                    && reopened.Read().Matches(reloaded) && !reopened.Save.IsEnabled, "Reopen with a clean draft");
            }
            finally { reopened.Close(); }
            Music.IsOn = !Music.IsOn;
            Require(HasPendingChanges(), "Protect pending edits");
        }
        catch (Exception error)
        {
            Environment.ExitCode = 1;
            Console.Error.WriteLine(error);
        }
        finally { allowClose = true; Close(); }
    }
}
