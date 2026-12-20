using System.Globalization;
using System.Security.Principal;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using UmbralBridge.Companion.PowerService;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.WinUI;

internal static class PowerWindow
{
    internal static Window CreateInstalled()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!Environment.UserInteractive || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)
            || !string.Equals(Environment.ProcessPath, PowerSetup.PairingPath, StringComparison.OrdinalIgnoreCase)
            || !PowerSetup.TrustedInstallation()) throw new UnauthorizedAccessException();
        using var existing = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + PowerSetup.Name);
        Environment.ExitCode = 3;
        var window = new Window();
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(24), MaxWidth = 520 };
        window.Content = new ScrollViewer { Content = panel };
        bool replace = existing != null;
        TextBlock Caption(string text)
        {
            var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(label);
            return label;
        }
        static string T(string en, string es, string hu) =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "es" => es, "hu" => hu, _ => en };

        window.Title = T("Pair physical PC", "Vincular equipo físico", "Fizikai számítógép párosítása");
        Caption(T("As a Home Assistant admin, open Private PCs → Administration → Pair physical PC. Paste the setup data below and check the address.",
            "Como administrador de Home Assistant, abre «PC privados» → «Administración» → «Vincular equipo físico». Pega los datos del instalador y revisa la dirección.",
            "Home Assistant rendszergazdaként nyisd meg a Private PCs → Administration → Pair physical PC menüt. Illeszd be az adatokat és ellenőrizd a címet."));
        if (replace) Caption(T("Pairing replaces the existing machine connection. Skip to keep it.",
            "Si vinculas, reemplazarás la conexión del equipo. Elige Omitir para conservarla.",
            "A párosítás lecseréli a gép kapcsolatát. A kihagyás megtartja."));
        Caption(T("Setup data or physical PC code", "Datos del instalador o código del equipo físico", "Telepítési adatok vagy a gép kódja"));
        var code = new PasswordBox();
        panel.Children.Add(code);
        code.MaxLength = 2048;
        Caption(T("Home Assistant URL (https://)", "URL de Home Assistant (https://)", "Home Assistant URL (https://)"));
        var server = new TextBox();
        panel.Children.Add(server);
        server.PlaceholderText = "https://homeassistant.example";
        Caption(T("The PC appears before sign-in. The service sends power, Windows uptime and disconnect reasons. Personal sessions are optional and separate.",
            "El equipo aparecerá antes de iniciar sesión. El servicio informa la energía, el tiempo de actividad de Windows y el motivo de desconexión. Las sesiones se vinculan aparte.",
            "A gép bejelentkezés előtt is megjelenik. Az energiaállapotot, a Windows üzemidejét és a bontás okát küldi. A személyes munkamenetek külön párosíthatók."));
        var message = Caption("");
        code.PasswordChanged += (_, _) =>
        {
            if (PowerSetup.ParseSetupData(code.Password) is not { } data) return;
            if (server.Text.Trim().Length != 0 &&
                !string.Equals(server.Text.Trim().TrimEnd('/'), data.Server, StringComparison.OrdinalIgnoreCase))
            {
                code.Password = "";
                message.Text = T("The addresses differ. Verify the server, clear the address and paste again.",
                    "Las direcciones no coinciden. Verifica el servidor, borra la dirección y vuelve a pegar los datos.",
                    "A címek eltérnek. Ellenőrizd a kiszolgálót, töröld a címet és illeszd be újra az adatokat.");
                return;
            }
            server.Text = data.Server;
            code.Password = data.Code;
            message.Text = "";
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        panel.Children.Add(buttons);
        Button ActionButton(string text)
        {
            var button = new Button { Content = text };
            buttons.Children.Add(button);
            return button;
        }
        var skip = ActionButton(T("Skip", "Omitir", "Kihagyás"));
        skip.Click += (_, _) => window.Close();
        var pair = ActionButton(T("Pair", "Vincular", "Párosítás"));
        window.AppWindow.Closing += (_, e) => e.Cancel = !pair.IsEnabled;
        pair.Click += async (_, _) =>
        {
            if (!PrivateClient.IsHex(code.Password.Trim(), 32) || string.IsNullOrWhiteSpace(server.Text))
            {
                message.Text = T("Paste the setup data or enter both the physical PC code and HTTPS address.",
                    "Pega los datos del instalador o completa el código del equipo físico y la dirección HTTPS.",
                    "Illeszd be a telepítési adatokat, vagy add meg a gép kódját és a HTTPS-címet.");
                return;
            }
            pair.IsEnabled = skip.IsEnabled = server.IsEnabled = code.IsEnabled = false;
            message.Text = T("Connecting…", "Conectando…", "Csatlakozás…");
            try
            {
                await PowerSetup.PairAsync(server.Text.Trim(), code.Password.Trim(), replace, CancellationToken.None);
                pair.IsEnabled = skip.IsEnabled = true;
                Environment.ExitCode = 0;
                window.Close();
            }
            catch (Exception)
            {
                message.Text = T("Pairing failed. Check the HTTPS address and try a new physical PC code.",
                    "No se pudo vincular. Revisa la dirección HTTPS y prueba con otro código de equipo físico.",
                    "Sikertelen párosítás. Ellenőrizd a HTTPS-címet, és próbáld új gépkóddal.");
                pair.IsEnabled = skip.IsEnabled = server.IsEnabled = code.IsEnabled = true;
            }
            finally { code.Password = ""; }
        };
        return window;
    }
}
