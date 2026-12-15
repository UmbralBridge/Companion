using System.Globalization;

namespace HASS.Agent.Companion.PowerService;

internal sealed class PowerPairForm : Form
{
    internal PowerPairForm(bool replace)
    {
        static string T(string en, string es, string hu) =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "es" => es, "hu" => hu, _ => en };

        Text = T("Pair physical PC", "Vincular equipo físico", "Fizikai számítógép párosítása");
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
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
            panel.Controls.Add(input);
            return input;
        }
        Caption(T("In Private PCs choose “Pair physical PC”. This service reports power and disconnect reasons even before login. Personal accounts pair separately in the app.",
            "En «PC privados», elige «Vincular equipo físico». El servicio informa la energía y el motivo de desconexión incluso antes de iniciar sesión. Cada cuenta se vincula aparte en la aplicación.",
            "A Privát PC-k kártyán válaszd a fizikai gép párosítását. A szolgáltatás bejelentkezés előtt is jelzi az áramellátást és a bontás okát. A személyes fiókok külön párosíthatók az alkalmazásban."));
        if (replace) Caption(T("Pairing replaces the existing machine connection. Skip to keep it.",
            "Si vinculas, reemplazarás la conexión del equipo. Elige Omitir para conservarla.",
            "A párosítás lecseréli a gép kapcsolatát. A kihagyás megtartja."));
        Caption(T("Home Assistant URL (https://)", "URL de Home Assistant (https://)", "Home Assistant URL (https://)"));
        var server = Field(false);
        server.PlaceholderText = "https://homeassistant.example";
        Caption(T("Physical PC code", "Código del equipo físico", "A fizikai gép kódja"));
        var code = Field(true);
        var message = Caption("");
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        panel.Controls.Add(buttons);
        Button ActionButton(string text)
        {
            var button = new Button { Text = text, AutoSize = true, Padding = new Padding(Dp(8), Dp(3), Dp(8), Dp(3)),
                Margin = new Padding(Dp(8), Dp(8), 0, 0) };
            buttons.Controls.Add(button);
            return button;
        }
        var skip = ActionButton(T("Skip", "Omitir", "Kihagyás"));
        skip.DialogResult = DialogResult.Cancel;
        CancelButton = skip;
        var pair = ActionButton(T("Pair", "Vincular", "Párosítás"));
        AcceptButton = pair;
        FormClosing += (_, e) => e.Cancel = !buttons.Enabled && e.CloseReason == CloseReason.UserClosing;
        pair.Click += async (_, _) =>
        {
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
