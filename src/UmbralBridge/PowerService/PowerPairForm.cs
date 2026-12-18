using System.Globalization;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.PowerService;

internal sealed class PowerPairForm : BrandedForm
{
    internal PowerPairForm(bool replace)
    {
        static string T(string en, string es, string hu) =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "es" => es, "hu" => hu, _ => en };

        Text = T("Pair physical PC", "Vincular equipo físico", "Fizikai számítógép párosítása");
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        Font = new Font("Segoe UI", 10f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        int Dp(int x) => (int)Math.Round(x * DeviceDpi / 96d);
        var panel = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, Padding = new Padding(Dp(20)), Dock = DockStyle.Fill
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dp(410)));
        Controls.Add(panel);
        Label Caption(string text)
        {
            var label = new Label { Text = text, AutoSize = true, MaximumSize = new Size(Dp(410), 0),
                Margin = new Padding(0, Dp(6), 0, Dp(5)) };
            panel.Controls.Add(label);
            return label;
        }
        TextBox Field(bool secret) {
            var input = new TextBox { UseSystemPasswordChar = secret, Dock = DockStyle.Top,
                Margin = new Padding(0, 0, 0, Dp(8)) };
            panel.Controls.Add(new ShellField(input) { Margin = input.Margin });
            return input;
        }
        Caption(T("As a Home Assistant admin, open Private PCs → Administration → Pair physical PC. Paste the setup data below and check the address.",
            "Como administrador de Home Assistant, abre «PC privados» → «Administración» → «Vincular equipo físico». Pega los datos del instalador y revisa la dirección.",
            "Home Assistant rendszergazdaként nyisd meg a Private PCs → Administration → Pair physical PC menüt. Illeszd be az adatokat és ellenőrizd a címet."));
        if (replace) Caption(T("Pairing replaces the existing machine connection. Skip to keep it.",
            "Si vinculas, reemplazarás la conexión del equipo. Elige Omitir para conservarla.",
            "A párosítás lecseréli a gép kapcsolatát. A kihagyás megtartja."));
        Caption(T("Setup data or physical PC code", "Datos del instalador o código del equipo físico", "Telepítési adatok vagy a gép kódja"));
        var code = Field(true);
        code.MaxLength = 2048;
        Caption(T("Home Assistant URL (https://)", "URL de Home Assistant (https://)", "Home Assistant URL (https://)"));
        var server = Field(false);
        server.PlaceholderText = "https://homeassistant.example";
        Caption(T("The PC appears before sign-in. The service sends power, Windows uptime and disconnect reasons. Personal sessions are optional and separate.",
            "El equipo aparecerá antes de iniciar sesión. El servicio informa la energía, el tiempo de actividad de Windows y el motivo de desconexión. Las sesiones se vinculan aparte.",
            "A gép bejelentkezés előtt is megjelenik. Az energiaállapotot, a Windows üzemidejét és a bontás okát küldi. A személyes munkamenetek külön párosíthatók."));
        var message = Caption("");
        code.TextChanged += (_, _) =>
        {
            if (PowerSetup.ParseSetupData(code.Text) is not { } data) return;
            if (server.Text.Trim().Length != 0 &&
                !string.Equals(server.Text.Trim().TrimEnd('/'), data.Server, StringComparison.OrdinalIgnoreCase))
            {
                code.Clear();
                message.Text = T("The addresses differ. Verify the server, clear the address and paste again.",
                    "Las direcciones no coinciden. Verifica el servidor, borra la dirección y vuelve a pegar los datos.",
                    "A címek eltérnek. Ellenőrizd a kiszolgálót, töröld a címet és illeszd be újra az adatokat.");
                return;
            }
            server.Text = data.Server;
            code.Text = data.Code;
            message.Text = "";
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        panel.Controls.Add(buttons);
        Button ActionButton(string text)
        {
            var button = new ShellButton { Text = text, AutoSize = true, Padding = new Padding(Dp(8), Dp(3), Dp(8), Dp(3)),
                Margin = new Padding(Dp(8), Dp(8), 0, 0) };
            buttons.Controls.Add(button);
            return button;
        }
        var skip = ActionButton(T("Skip", "Omitir", "Kihagyás"));
        skip.DialogResult = DialogResult.Cancel;
        CancelButton = skip;
        var pair = ActionButton(T("Pair", "Vincular", "Párosítás"));
        pair.Tag = "primary";
        AcceptButton = pair;
        FormClosing += (_, e) => e.Cancel = !buttons.Enabled && e.CloseReason == CloseReason.UserClosing;
        pair.Click += async (_, _) =>
        {
            if (!PrivateAccess.PrivateClient.IsHex(code.Text.Trim(), 32) || string.IsNullOrWhiteSpace(server.Text))
            {
                message.Text = T("Paste the setup data or enter both the physical PC code and HTTPS address.",
                    "Pega los datos del instalador o completa el código del equipo físico y la dirección HTTPS.",
                    "Illeszd be a telepítési adatokat, vagy add meg a gép kódját és a HTTPS-címet.");
                return;
            }
            buttons.Enabled = server.Enabled = code.Enabled = false;
            message.Text = T("Connecting…", "Conectando…", "Csatlakozás…");
            try
            {
                await PowerSetup.PairAsync(server.Text.Trim(), code.Text.Trim(), replace, CancellationToken.None);
                buttons.Enabled = true;
                DialogResult = DialogResult.OK;
            }
            catch (Exception)
            {
                message.Text = T("Pairing failed. Check the HTTPS address and try a new physical PC code.",
                    "No se pudo vincular. Revisa la dirección HTTPS y prueba con otro código de equipo físico.",
                    "Sikertelen párosítás. Ellenőrizd a HTTPS-címet, és próbáld új gépkóddal.");
                buttons.Enabled = server.Enabled = code.Enabled = true;
            }
            finally { code.Clear(); }
        };
    }
}
