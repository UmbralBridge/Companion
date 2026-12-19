using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UmbralBridge.Companion.PrivateAccess;
using static UmbralBridge.Companion.Localization.Strings;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private sealed class RuleRow
    {
        internal readonly TextBox Name = new() { Header = Get("Private.RuleName"), MaxLength = 64 };
        internal readonly ComboBox Kind = new() { Header = Get("Private.RuleCondition"),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        internal readonly TextBox Pattern = new() { Header = Get("Private.RulePattern"), MaxLength = 128 };
        internal readonly StackPanel Content = new() { Spacing = 8 };

        internal RuleRow(LocalRule rule, int number)
        {
            Name.Text = rule.Name;
            Pattern.Text = rule.Text;
            Kind.ItemsSource = Enum.GetValues<RuleKind>().Select(k => Get("Private.Rule" + k)).ToArray();
            Kind.SelectionChanged += (_, _) =>
            {
                var kind = (RuleKind)Kind.SelectedIndex;
                Pattern.Visibility = PreviewSettings.NeedsPattern(kind) ? Visibility.Visible : Visibility.Collapsed;
                Pattern.PlaceholderText = kind switch
                {
                    RuleKind.Window => "Firefox",
                    RuleKind.Media => "S02E01",
                    _ => "vlc.exe"
                };
            };
            Kind.SelectedIndex = (int)rule.Kind;
            Content.Children.Add(new TextBlock { Text = $"#{number}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            Content.Children.Add(Name);
            Content.Children.Add(Kind);
            Content.Children.Add(Pattern);
        }

        internal LocalRule? ReadRule()
        {
            var kind = (RuleKind)Kind.SelectedIndex;
            bool needsText = PreviewSettings.NeedsPattern(kind);
            if (needsText && string.IsNullOrWhiteSpace(Pattern.Text)) return null;
            return new(kind, needsText ? Pattern.Text.Trim() : "", Name.Text.Trim());
        }
    }

    private bool dialogOpen;

    private async void OpenPrivacy(object sender, RoutedEventArgs args)
    {
        if (dialogOpen) return;
        dialogOpen = true;
        try { await CreateRulesDialog().ShowAsync(); }
        finally { dialogOpen = false; }
    }

    private ContentDialog CreateRulesDialog()
    {
        var window = new ToggleSwitch { Header = Get("Private.SendWindow"), IsOn = rules.SendWindow };
        var media = new ToggleSwitch { Header = Get("Private.SendMedia"), IsOn = rules.SendMedia };
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(window);
        panel.Children.Add(media);
        panel.Children.Add(new TextBlock { Text = Get("Private.RuleHint"), TextWrapping = TextWrapping.Wrap });
        var rows = rules.Slots.Select((slot, i) => new RuleRow(slot, i + 1)).ToArray();
        foreach (var row in rows) panel.Children.Add(row.Content);

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme, Title = Get("Private.Rules"),
            Content = new ScrollViewer { Content = panel, MaxHeight = Math.Max(140, Root.ActualHeight - 240) },
            PrimaryButtonText = PreviewText("Aplicar", "Apply"), CloseButtonText = Get("Private.Cancel")
        };
        var slots = new LocalRule[rows.Length];
        dialog.PrimaryButtonClick += (_, click) =>
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].ReadRule() is { } rule) { slots[i] = rule; continue; }
                click.Cancel = true;
                var field = rows[i].Pattern;
                field.Header = Get("Private.RuleMissing");
                field.Focus(FocusState.Programmatic);
                field.StartBringIntoView();
                return;
            }
            rules = new PrivateRules(window.IsOn, media.IsOn, slots);
            Changed();
        };
        return dialog;
    }
}
